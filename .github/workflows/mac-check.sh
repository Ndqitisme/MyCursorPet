# temporary: what happened, in the log
python3 - <<'P'
import json,glob,os
for f in sorted(glob.glob(os.path.expanduser('~/Library/Logs/DiagnosticReports/MyCursorPet*.ips'))):
    t=open(f).read().split('\n',1)[1]; d=json.loads(t); print('CRASH',f, d.get('exception'), d.get('asi'))
    im=d['usedImages']; th=d['threads'][d['faultingThread']]
    for fr in th['frames'][:28]: print('CRASH  ',im[fr['imageIndex']].get('name'),fr.get('symbol'),fr.get('sourceLine'),fr.get('imageOffset'))
P
for f in shots/*.png; do
  [ -e "$f" ] || continue
  sips -Z 1100 -s format jpeg -s formatOptions 70 "$f" --out /tmp/x.jpg >/dev/null 2>&1 || continue
  echo "IMG $(basename $f .png)"; base64 -i /tmp/x.jpg | fold -w 4000 | sed 's/^/B64 /'; echo "END"
done
