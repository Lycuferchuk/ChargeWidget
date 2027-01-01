import glob, os, shutil, sqlite3, tempfile, time
seen = set(); src = os.path.expandvars(r'%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db')
t0 = time.time()
while time.time() - t0 < 28:
    try:
        d = tempfile.mkdtemp()
        for f in glob.glob(src + '*'): shutil.copy(f, d)
        rows = sqlite3.connect(os.path.join(d, 'wpndatabase.db')).execute("select Id, Type, Payload from Notification where Type='toast'").fetchall()
        now = {r[0] for r in rows}
        for i, t, p in rows:
            if (i, p) not in seen: seen.add((i, p)); print('TOAST %.0fs' % (time.time() - t0), i, p if isinstance(p, str) else p.decode('utf-8', 'replace'), flush=True)
    except Exception as e: print('DB', e, flush=True)
    time.sleep(1)
