"""DONE_<kat>.dxf yazilari <-> done-listesi.xlsx uyumu (bagimsiz okuma).

Kiris etiketi "<UniqueName> (bw/h)" ile baslayan grubun MONTAJ/ALT/GOVDE yazilari ve
mesnet ILAVE yazilari (kiris ucuna en yakin, kiris dogrultusunda) Excel'le karsilastirilir.
Kullanim: python done_dxf_uyum.py <KirisDone cikti klasoru>
"""
import csv, math, os, re, sys, glob
from collections import defaultdict
import ezdxf, openpyxl

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")
kl = sys.argv[1]
wb = openpyxl.load_workbook(os.path.join(kl, "done-listesi.xlsx"), read_only=True, data_only=True)
s = list(wb["Done"].iter_rows(values_only=True)); ix = {k: i for i, k in enumerate(s[0])}
done = {(r[ix["Story"]], str(r[ix["UniqueName"]])): {k: r[i] for k, i in ix.items()} for r in s[1:] if r[ix["Story"]]}
kir = list(csv.DictReader(open(os.path.join(kl, "csv", "kirisler.csv"), encoding="utf-8-sig")))
lab2uid = {(r[ix["Story"]], str(r[ix["Beam"]])): str(r[ix["UniqueName"]]) for r in s[1:] if r[ix["Story"]]}

def n(v):
    try: return int(float(v))
    except (TypeError, ValueError): return 0

def don(a, c): return f"{a}%%c{c}" if a else None
hata = defaultdict(list); say = defaultdict(int)
for yol in sorted(glob.glob(os.path.join(kl, "DONE_*.dxf"))):
    kat = os.path.basename(yol)[5:-4]
    m = ezdxf.readfile(yol).modelspace()
    yaz = [e for e in m if e.dxftype() == "TEXT"]
    # --- kiris gruplari (etiketten sonraki MONTAJ/ALT/GOVDE) ---
    akt = None
    for e in yaz:
        t = e.dxf.text.strip(); L = e.dxf.layer
        if L == "DONE_ETIKET":
            mm = re.match(r"^(\S+) \((\d+)/(\d+)\)$", t)
            akt = (kat, mm.group(1)) if mm and (kat, mm.group(1)) in done else None
            if akt: say["kiris"] += 1
            continue
        if not akt: continue
        d = done[akt]
        for lay, rol in (("DONE_MONTAJ", "montaj"), ("DONE_ALT", "alt"), ("DONE_GOVDE", "govde")):
            if L == lay:
                bek = f"{rol.upper()} {don(n(d[rol + '_adet']), n(d[rol + '_cap']))}"
                if t.rstrip("*").split(" (")[0].strip() != bek:
                    hata[rol].append(f"{kat}/{d['Beam']} ({akt[1]}): cizim '{t}' <> excel '{bek}'")
        if L == "DONE_ETRIYE":
            mm = re.search(r"\((\d+)C\)", t)
            if mm and int(mm.group(1)) != n(d["ciroz_adedi"]):
                hata["ciroz"].append(f"{kat}/{d['Beam']}: cizim '{t}' <> excel ciroz {d['ciroz_adedi']}")
    # --- ilave: kiris uclarina gore ---
    uclar = []  # (x, y, aci, beklenen ilave metni, kiris)
    for r in kir:
        if r["kat"] != kat: continue
        uid = lab2uid.get((kat, r["kiris"]))
        d = done.get((kat, uid))
        if not d: continue
        xi, yi, xj, yj = (float(r[k]) for k in ("xi", "yi", "xj", "yj"))
        aci = math.degrees(math.atan2(yj - yi, xj - xi)) % 180
        for (x, y), u in (((xi, yi), "I"), ((xj, yj), "J")):
            uclar.append((x, y, aci, don(n(d[f"ilave_adet_{u}"]), n(d[f"ilave_cap_{u}"])), f"{r['kiris']}.{u}"))
    # "*" isaretli ilaveler (montaj+ilave tek siraya sigmiyor) UYARI katmanina yazilir; lejant ornekleri haric
    lej = [e.dxf.insert for e in yaz if e.dxf.layer == "DONE_ETIKET" and e.dxf.text.startswith("<id>")]
    il = [e for e in yaz if e.dxf.layer in ("DONE_ILAVE", "UYARI") and e.dxf.text.startswith("ILAVE")
          and not any(abs(e.dxf.insert.x - q.x) < 0.3 and -12 < e.dxf.insert.y - q.y < 1 for q in lej)]
    kullanildi = set()
    for e in il:
        say["ilave"] += 1
        x, y = e.dxf.insert[0], e.dxf.insert[1]; rot = e.dxf.rotation % 180
        aday = [(math.hypot(x - ux, y - uy), i) for i, (ux, uy, a, _, _) in enumerate(uclar)
                if min(abs(a - rot), 180 - abs(a - rot)) < 5 and math.hypot(x - ux, y - uy) < 3.0]
        if not aday:
            hata["ilave_sahipsiz"].append(f"{kat}: '{e.dxf.text}' ({x:.1f},{y:.1f}) yakininda ayni dogrultuda kiris ucu yok"); continue
        dmin = min(aday)[0]
        yakin = [i for dd, i in aday if dd < dmin + 0.6]  # ayni mesnetteki iki kiris ucu
        bek = {uclar[i][3] for i in yakin}
        kullanildi.update(yakin)
        metin = e.dxf.text[6:].rstrip("*").split(" (")[0]
        if metin not in bek:
            hata["ilave"].append(f"{kat}: cizim '{e.dxf.text}' <> excel {[uclar[i][4] + '=' + str(uclar[i][3]) for i in yakin]}")
    for i, (x, y, a, b, k) in enumerate(uclar):
        if b and i not in kullanildi:
            hata["ilave_cizilmemis"].append(f"{kat}/{k}: excel ilave {b} cizimde yok ({x:.1f},{y:.1f})")
print(f"Denetlenen: {say['kiris']} kiris etiketi, {say['ilave']} ilave yazisi")
for k in ("montaj", "alt", "govde", "ciroz", "ilave", "ilave_sahipsiz", "ilave_cizilmemis"):
    print(f"\n[{k}] {len(hata[k])}")
    for h in hata[k][:12]: print("   " + h)
