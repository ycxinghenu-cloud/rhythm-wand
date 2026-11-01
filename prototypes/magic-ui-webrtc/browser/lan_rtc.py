"""Keep this relay's WebRTC sockets and mDNS discovery on the selected LAN.

aiortc/aioice do not expose an interface selector. Install these two process-local
adapters before creating peers; never edit the installed dependency or OS routes.
"""
import asyncio
import ipaddress
import socket

from aioice import ice, mdns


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
