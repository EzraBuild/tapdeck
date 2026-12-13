import socket, subprocess, threading, time, re, sys
stop = False
def keepalive(interval):
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    while not stop:
        s.sendto(b'\0', ('192.168.1.1', 9))
        time.sleep(interval)
interval = float(sys.argv[1])
if interval > 0:
    threading.Thread(target=keepalive, args=(interval,), daemon=True).start()
out = subprocess.run(['ping', '-n', '150', '-w', '1000', '192.168.1.1'], capture_output=True, text=True).stdout
stop = True
v = sorted(int(m.group(1)) for m in (re.search(r'time[=<](\d+)ms', l) for l in out.splitlines()) if m)
p = lambda q: v[min(len(v)-1, int(-(-q*len(v)//1))-1)]
print(f'keepalive={interval}s n={len(v)} p50={p(.5)} p95={p(.95)} p99={p(.99)} max={v[-1]}')
