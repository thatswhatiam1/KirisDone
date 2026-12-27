"""
SINAMA MATRISI: senaryo x tohum modelleri, her biri butun ayar VERSIYONLARIYLA kosulur,
bagimsiz denetciyle kontrol edilir; hata oranlari tablolanir.

Kullanim: python matris.py <calisma-klasoru> [tohum-sayisi] [surum-etiketi]
"""
import json
import os
import subprocess
import sys
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor

BURASI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, BURASI)
import denetci  # noqa: E402
import uret     # noqa: E402

def _kosucu():
    """Derlenmis kosucu: Windows'ta %LOCALAPPDATA%\\KirisDone-derleme altinda (Directory.Build.props)."""
    ad = "Sinama.exe" if os.name == "nt" else "Sinama"
    adaylar = [os.environ.get("KOSUCU", "")]
    if os.environ.get("LOCALAPPDATA"):
        adaylar.append(os.path.join(os.environ["LOCALAPPDATA"], "KirisDone-derleme", "Sinama", "bin", "Release", "net8.0", ad))
    adaylar.append(os.path.join(BURASI, "kosucu", "bin", "Release", "net8.0", ad))
    return next((a for a in adaylar if a and os.path.exists(a)), adaylar[-1])


KOSUCU = _kosucu()

TUM_CAP = [14, 16, 20, 22, 25, 28, 32]
# ad: (AYAR, PARAM, denetci ayari)
VERSIYONLAR = {
    "V00 varsayilan":            ("", "", {}),
    "V01 puanli":                ("PuanliSecim=1", "", {}),
    "V02 ikinci sira yasak":     ("IkinciSiraYasak=1", "", {"ikinci_yasak": True}),
    "V03 surekli montaj+alt":    ("MontajSurekli=1;AltDonatiSurekli=1", "", {}),
    "V04 montaj!=alt":           ("MontajAltEsit=0", "", {}),
    "V05 cift adet":             ("AdetCiftOlsun=1", "", {}),
    "V06 oran 0.25":             ("", "SurekliUstOran=0.25", {"oran": 0.25}),
    "V07 oran 0.80":             ("", "SurekliUstOran=0.80", {"oran": 0.80}),
    "V08 smin 25":               ("", "AsgariCubukAraligiMm=25", {"smin": 25.0}),
    "V09 smin40 azcubuk/ic yok": ("IlaveAzAdetTercihi=0;EnAzBirIcEtriye=0", "AsgariCubukAraligiMm=40", {"smin": 40.0, "ic_etriye": False}),
    "V10 fck 25":                ("", "Fck=25", {"fck": 25.0}),
    "V11 uc kesitli":            ("UcKesitliCozum=1", "", {}),
    "V12 sarilma otomatik":      ("SarilmaAraligiOtomatik=1", "", {}),
    "V13 DTS 3-4":               ("", "Dts=UcVeyaDort", {"dts34": True}),
    "V14 dar cap listesi":       ("", "MontajCaplar=14,16,20;AltCaplar=14,16,20;IlaveCaplar=14,16,20", {"caplar": [14, 16, 20]}),
    "V15 puanli+surekli+ikinci": ("PuanliSecim=1;MontajSurekli=1;IkinciSiraYasak=1", "", {"ikinci_yasak": True}),
}


def kos(model, versiyon, klasor):
    ayar, param, dayar = VERSIYONLAR[versiyon]
    etiket = os.path.basename(model)[:-5] + "__" + versiyon.split()[0]
    js = os.path.join(klasor, etiket + ".json")
    env = dict(os.environ, AYAR=ayar, PARAM=param, CIKTI=os.path.join(klasor, "c", etiket))
    p = subprocess.run([KOSUCU, model, js], env=env, capture_output=True, text=True, timeout=600)
    if p.returncode != 0 or not os.path.exists(js):
        return versiyon, model, {"cokme": (p.stdout + p.stderr)[-400:]}
    return versiyon, model, denetci.denetle(model, js, dayar)


def main():
    klasor = sys.argv[1]
    tohum = int(sys.argv[2]) if len(sys.argv) > 2 else 2
    etiket = sys.argv[3] if len(sys.argv) > 3 else "sonuc"
    os.makedirs(klasor, exist_ok=True)
    modeller = []
    for sc in uret.SENARYOLAR:
        for t in range(1, tohum + 1):
            yol = os.path.join(klasor, f"{sc}-{t}.xlsx")
            if not os.path.exists(yol):
                uret.yaz(uret.bina_uret(sc, t * 101), yol)
            modeller.append(yol)
    for m in modeller:
        denetci.ham_oku(m)          # onbellek

    isler = [(m, v) for m in modeller for v in VERSIYONLAR]
    with ThreadPoolExecutor(2) as ex:
        sonuclar = list(ex.map(lambda a: kos(a[0], a[1], klasor), isler))

    # ---- ozet ----
    tablo = defaultdict(lambda: {"kiris": 0, "sessiz_kiris": 0, "bayrakli_kiris": 0, "cokme": 0, "cikti_hata": 0})
    kodlar = Counter()
    ornek = defaultdict(list)
    for v, m, s in sonuclar:
        t = tablo[v]
        if "cokme" in s:
            t["cokme"] += 1
            ornek["COKME"].append(f"{v} {os.path.basename(m)}: {s['cokme'][:200]}")
            continue
        t["kiris"] += s["kiris"]
        t["cikti_hata"] += len(s["cikti_hata"])
        for h in s["cikti_hata"]:
            ornek["CIKTI"].append(f"{v} {os.path.basename(m)}: {h[:200]}")
        sessiz = {k for kod, k, ss, _ in s["bulgu"] if ss and not kod.startswith("KOLON_SARILMA")}
        bayr = {k for kod, k, ss, _ in s["bulgu"] if not ss}
        t["sessiz_kiris"] += len(sessiz)
        t["bayrakli_kiris"] += len(bayr - sessiz)
        for kod, k, ss, msg in s["bulgu"]:
            kodlar[(kod, ss)] += 1
            if ss and len(ornek[kod]) < 6:
                ornek[kod].append(f"{v} | {os.path.basename(m)} {k}: {msg}")

    satir = [f"{'versiyon':28s} {'kiris':>6s} {'sessiz%':>8s} {'bayrakli%':>9s} cokme cikti"]
    top = Counter()
    for v in VERSIYONLAR:
        t = tablo[v]
        for k2 in t: top[k2] += t[k2]
        n = max(t["kiris"], 1)
        satir.append(f"{v:28s} {t['kiris']:6d} {100 * t['sessiz_kiris'] / n:7.2f}% {100 * t['bayrakli_kiris'] / n:8.2f}% "
                     f"{t['cokme']:5d} {t['cikti_hata']:5d}")
    n = max(top["kiris"], 1)
    satir.append(f"{'TOPLAM':28s} {top['kiris']:6d} {100 * top['sessiz_kiris'] / n:7.2f}% {100 * top['bayrakli_kiris'] / n:8.2f}% "
                 f"{top['cokme']:5d} {top['cikti_hata']:5d}")
    satir.append("")
    satir.append("kontrol bazinda (sessiz / bayrakli bulgu sayisi):")
    for kod in denetci.KONTROLLER:
        a, b = kodlar[(kod, True)], kodlar[(kod, False)]
        if a or b:
            satir.append(f"  {kod:18s} {a:6d} / {b:6d}   {denetci.KONTROLLER[kod][0]}")
    satir.append("")
    for kod, l in ornek.items():
        satir.append(f"ORNEK {kod}:")
        satir += ["   " + x for x in l[:6]]
    metin = "\n".join(satir)
    open(os.path.join(klasor, f"{etiket}.txt"), "w").write(metin)
    json.dump({v: tablo[v] for v in VERSIYONLAR} | {"_kod": {f"{k}|{s}": c for (k, s), c in kodlar.items()}},
              open(os.path.join(klasor, f"{etiket}.json"), "w"), indent=1)
    print(metin)


if __name__ == "__main__":
    main()
