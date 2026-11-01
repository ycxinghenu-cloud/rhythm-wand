import asyncio, ipaddress, time
from aiortc.sdp import candidate_from_sdp
from aioice import ice as aioice_ice, mdns
import os
LAN_IP = os.environ.get("WAND_LAN_IP", "")

def lan_answer(sdp):
    """Advertise only the selected LAN address; never a VPN, public, STUN or TURN candidate."""
    private_ranges=[ipaddress.ip_network(n) for n in ('10.0.0.0/8','172.16.0.0/12','192.168.0.0/16')]
    lines=[]
    candidates=0
    for line in sdp.splitlines():
        if line.startswith('a=candidate:'):
            parts=line.split()
            try:address=ipaddress.ip_address(parts[4])
            except (ValueError,IndexError):continue
            if len(parts)<8 or parts[7]!='host' or not any(address in network for network in private_ranges):continue
            if LAN_IP and str(address)!=LAN_IP:continue
            candidates+=1
        lines.append(line)
    if not candidates:raise ValueError('No LAN candidate: connect the computer to the phone hotspot, then restart.')
    return '\r\n'.join(lines)+'\r\n'

def split_offer(sdp):
    """Answer without waiting for mDNS; resolve both legacy and trickled candidates later."""
    lines=[];candidates=[];mid=None;index=-1;section=[]
    for line in sdp.splitlines():
        if line.startswith('m='):
            index+=1;mid=None;section=[]
        if line.startswith('a=mid:'):
            mid=line[6:]
            for item in section:item['sdpMid']=mid
        if line.startswith('a=candidate:'):
            item={'candidate':line[2:],'sdpMid':mid,'sdpMLineIndex':index}
            candidates.append(item);section.append(item)
        elif line!='a=end-of-candidates':lines.append(line)
    return '\r\n'.join(lines)+'\r\n',candidates


async def accept_candidates(peer,queue,diagnostics):
    # Keep ICE open while the browser receives our answer and probes the selected
    # LAN interface. Some iPhone hotspot mDNS names are unavailable, but incoming
    # authenticated ICE checks can still discover the actual hotspot address.
    deadline=time.monotonic()+20
    while peer.connectionState not in ('closed','failed','connected'):
        remaining=deadline-time.monotonic()
        if remaining<=0:break
        try:item=await asyncio.wait_for(queue.get(),min(remaining,.5))
        except asyncio.TimeoutError:continue
        if item is None:continue # Do not prematurely end discovery after failed mDNS.
        try:
            raw=item.get('candidate','')
            if not isinstance(raw,str) or len(raw)>2048:continue
            candidate=candidate_from_sdp(raw.removeprefix('candidate:'))
            if candidate.type!='host' or candidate.protocol.lower()!='udp':continue
            candidate.sdpMid=item.get('sdpMid')
            candidate.sdpMLineIndex=item.get('sdpMLineIndex')
            if candidate.sdpMid is None and candidate.sdpMLineIndex is None:continue
            if mdns.is_mdns_hostname(candidate.ip):
                # Bound discovery on the selected interface; never consult system DNS.
                resolver=await aioice_ice.get_or_create_mdns_protocol(peer.sctp.transport.transport._connection)
                address=await resolver.resolve(candidate.ip,timeout=1)
                if not address:
                    diagnostics['unresolvedMdns']=diagnostics.get('unresolvedMdns',0)+1
                    continue
                candidate.ip=address
            address=ipaddress.ip_address(candidate.ip)
            if not any(address in ipaddress.ip_network(n) for n in ('10.0.0.0/8','172.16.0.0/12','192.168.0.0/16')):
                diagnostics['ignoredNonLan']=diagnostics.get('ignoredNonLan',0)+1
                continue
            await peer.addIceCandidate(candidate)
            diagnostics['resolvedPhoneCandidates']=[{'address':c.ip,'port':c.port,'type':c.type}
                for c in peer.sctp.transport.transport.getRemoteCandidates()][:12]
        except (ValueError,TypeError,AttributeError,IndexError,AssertionError):
            diagnostics['invalidCandidates']=diagnostics.get('invalidCandidates',0)+1
    if peer.connectionState not in ('closed','failed','connected'):
        await peer.addIceCandidate(None)


