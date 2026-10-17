"""Real LAN socket regression; pass the computer's current hotspot IPv4 address.

Checks interface selection and a multicast query/response on that interface.
This is not a substitute for an iPhone-to-computer connectivity test.
"""
import asyncio
from pathlib import Path
import socket
import sys
import uuid

sys.path.insert(0, str(Path(__file__).parent / 'vendor'))
from aiortc import RTCIceGatherer
from lan_rtc import configure_lan, create_lan_mdns_protocol


async def main(address):
    configure_lan(address)
    gatherer = RTCIceGatherer(iceServers=[])
    try:
        await gatherer.gather()
        candidates = [c.ip for c in gatherer.getLocalCandidates()]
        assert candidates and set(candidates) == {address}, candidates
    finally:
        await gatherer._connection.close()
    publisher = await create_lan_mdns_protocol(address)
    resolver = None
    try:
        resolver = await create_lan_mdns_protocol(address)
        hostname = str(uuid.uuid4()) + '.local'
        await publisher.publish(hostname, address)
        resolved = await resolver.resolve(hostname, 3)
        assert resolved == address, ('LAN mDNS round-trip failed', resolved)
        outgoing = publisher.tx_transport.get_extra_info('socket').getsockopt(
            socket.IPPROTO_IP, socket.IP_MULTICAST_IF, 4)
        assert socket.inet_ntoa(outgoing) == address
        print('PASS: LAN-only ICE candidates, selected multicast interface, real LAN mDNS query/response')
    finally:
        if resolver:
            await resolver.close()
        await publisher.close()


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('Usage: python Tools/test_lan_rtc.py HOTSPOT_IPV4')
    asyncio.run(main(sys.argv[1]))
