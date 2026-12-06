"""Keep this relay's WebRTC sockets and mDNS discovery on the selected LAN.

aiortc/aioice do not expose an interface selector. Install these process-local
adapters before creating peers; never edit the installed dependency or OS routes.
"""
import asyncio
import ipaddress
import socket

from aioice import ice, mdns
from aiortc import rtcicetransport


class LanIceConnection(ice.Connection):
    # AI辅助：结合手机自开热点的失败日志协助调整候选地址处理，首个失败后给后续可用地址保留连接机会。
    def check_complete(self, pair):
        # aioice 0.10.2 can fail the entire checklist even while the answerer
        # is still accepting candidates. Keep the failed pair failed; a later
        # authenticated check from the hotspot may nominate a different pair.
        if (not self.ice_controlling and not self._remote_candidates_end
                and pair.state is ice.CandidatePair.State.FAILED):
            pair.task = None
            return
        super().check_complete(pair)

    def check_periodic(self):
        if self._closed:
            return False
        checking = super().check_periodic()
        if (not checking and not self.ice_controlling and self._remote_candidates_end
                and not self._check_list_done and self._check_list):
            # The relay ends candidate collection at its existing 20 s deadline.
            # If all checks already failed, none will call check_complete again.
            if all(pair.state is ice.CandidatePair.State.FAILED and pair.task is None
                   for pair in self._check_list):
                super().check_complete(self._check_list[-1])
        return checking


async def create_lan_mdns_protocol(address):
    loop = asyncio.get_running_loop()
    interface = socket.inet_aton(address)
    sockets = []
    transports = []
    try:
        # Match aioice's separate transmit/receive sockets, but explicitly select
        # the hotspot for both outgoing multicast and group membership.
        for _ in range(2):
            sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            sockets.append(sock)
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            if hasattr(socket, 'SO_REUSEPORT'):
                sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEPORT, 1)
        tx, rx = sockets
        tx.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_IF, interface)
        tx.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_TTL, 255)
        tx.bind(('', mdns.MDNS_PORT))
        rx.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP,
                      socket.inet_aton(mdns.MDNS_ADDRESS) + interface)
        rx.bind(('', mdns.MDNS_PORT))
        tx_transport, _ = await loop.create_datagram_endpoint(asyncio.DatagramProtocol, sock=tx)
        transports.append(tx_transport)
        rx_transport, protocol = await loop.create_datagram_endpoint(
            lambda: mdns.MDnsProtocol(tx_transport=tx_transport), sock=rx)
        transports.append(rx_transport)
        return protocol
    except BaseException:
        for transport in transports:
            transport.close()
        for sock in sockets:
            sock.close()
        raise


def configure_lan(address):
    address = str(ipaddress.IPv4Address(address))
    ranges = ('10.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16')
    if not any(ipaddress.ip_address(address) in ipaddress.ip_network(n) for n in ranges):
        raise ValueError('WAND_LAN_IP must be a physical LAN IPv4 address.')
    # Fail early if the selected address disappeared after changing networks.
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as check:
        check.bind((address, 0))

    def addresses(use_ipv4, use_ipv6):
        return [address] if use_ipv4 else []

    async def discovery():
        return await create_lan_mdns_protocol(address)

    ice.get_host_addresses = addresses
    mdns.create_mdns_protocol = discovery
    rtcicetransport.Connection = LanIceConnection
