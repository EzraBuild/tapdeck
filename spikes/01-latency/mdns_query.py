import socket, struct, sys, time
name = sys.argv[1].lower() + '.local'
hdr = struct.pack('>HHHHHH', 0, 0, 1, 0, 0, 0)
body = b''.join(bytes([len(p)]) + p.encode() for p in name.split('.')) + b'\0' + struct.pack('>HH', 1, 0x8001)
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
s.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_IF, socket.inet_aton(sys.argv[2]))
s.bind((sys.argv[2], 0)); s.settimeout(2)
s.sendto(hdr + body, ('224.0.0.251', 5353))
def skipname(d, i):
    while True:
        l = d[i]
        if l == 0: return i + 1
        if l & 0xC0 == 0xC0: return i + 2
        i += l + 1
try:
    data, addr = s.recvfrom(4096)
    qd, an, ns, ar = struct.unpack('>HHHH', data[4:12]); i = 12
    for _ in range(qd): i = skipname(data, i) + 4
    for _ in range(an + ns + ar):
        i = skipname(data, i); typ, cls, ttl, rdlen = struct.unpack('>HHIH', data[i:i+10]); i += 10
        if typ == 1: print('A', socket.inet_ntoa(data[i:i+4]), 'ttl', ttl)
        elif typ == 28: print('AAAA', socket.inet_ntop(socket.AF_INET6, data[i:i+16]))
        i += rdlen
except socket.timeout: print('timeout')
