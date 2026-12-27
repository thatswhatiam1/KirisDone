"""
RASTGELE (fuzz) SINAMA: her tohumda senaryo parametreleri ve ayar bilesimi rastgele secilir
(20-150 cm genislik, 25-150 cm yukseklik, 0.8-12 m aciklik, 1-5 kat, konsol / tali / perde /
eksenel acik-kapali, ayarlar karisik). Cokme ve SESSIZ hata aranir.

Kullanim: python rastgele.py <klasor> <ilk-tohum> <son-tohum>
"""
import os
import random
import subprocess
import sys
from collections import Counter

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

AYAR_SECENEK = ["PuanliSecim=1", "IkinciSiraYasak=1", "MontajSurekli=1", "AltDonatiSurekli=1", "MontajAltEsit=0",
                "AdetCiftOlsun=1", "IlaveAzAdetTercihi=0", "EnAzBirIcEtriye=0", "SarilmaAraligiOtomatik=1"]


def senaryo(rnd):
    kesit = [(rnd.choice([20, 25, 30, 35, 40, 50, 60, 80, 100, 150]), rnd.choice([25, 30, 40, 50, 60, 70, 80, 100, 120, 150]))
             for _ in range(rnd.randint(1, 6))]
    a = rnd.uniform(0.8, 6.0)
    return dict(kat=rnd.randint(1, 5), nx=rnd.randint(1, 5), ny=rnd.randint(1, 4), acik=(a, a + rnd.uniform(0, 6)),
                kesit=kesit, talep=(rnd.uniform(0.05, 0.8), rnd.uniform(0.8, 2.2)),
                konsol=rnd.random() < 0.5, tali=rnd.random() < 0.5, perde=rnd.random() < 0.4, eksenel=rnd.random() < 0.5)


def main():
    klasor, t0, t1 = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
    os.makedirs(klasor, exist_ok=True)
    say = Counter()
    kiris = sessiz_kiris = 0
    ornek = []
    for t in range(t0, t1 + 1):
        rnd = random.Random(t)
        uret.SENARYOLAR["_r"] = senaryo(rnd)
        model = os.path.join(klasor, f"r{t}.xlsx")
        uret.yaz(uret.bina_uret("_r", t), model)
        ayar = ";".join(x for x in AYAR_SECENEK if rnd.random() < 0.3)
        smin = rnd.choice([25, 30, 40, 50, 60])
        oran = rnd.choice([0.25, 0.35, 0.45, 0.6, 0.8])
        caplar = rnd.choice([[14, 16, 20, 22, 25, 28, 32], [12, 14, 16, 20], [16, 20, 25], [14, 16, 20, 22, 25, 28]])
        cs = ",".join(map(str, caplar))
        param = f"AsgariCubukAraligiMm={smin};SurekliUstOran={oran};MontajCaplar={cs};AltCaplar={cs};IlaveCaplar={cs}"
        js = os.path.join(klasor, f"r{t}.json")
        env = dict(os.environ, AYAR=ayar, PARAM=param, CIKTI=os.path.join(klasor, f"c{t}"))
        p = subprocess.run([KOSUCU, model, js], env=env, capture_output=True, text=True, timeout=900)
        if p.returncode != 0 or '"hata":null' not in open(js).read().replace(" ", ""):
            say["COKME"] += 1
            ornek.append(f"r{t} COKME [{ayar} | {param}]: {(p.stdout + p.stderr)[-300:]}")
            continue
        s = denetci.denetle(model, js, {"smin": smin, "oran": oran, "caplar": caplar,
                                         "ikinci_yasak": "IkinciSiraYasak=1" in ayar,
                                         "ic_etriye": "EnAzBirIcEtriye=0" not in ayar})
        kiris += s["kiris"]
        if s["cikti_hata"]:
            say["CIKTI_HATA"] += len(s["cikti_hata"])
            ornek += [f"r{t} CIKTI: {h[:200]}" for h in s["cikti_hata"][:2]]
        sk = set()
        for kod, k, ss, msg in s["bulgu"]:
            say[(kod, ss)] += 1
            if ss and not kod.startswith("KOLON_SARILMA"):
                sk.add(k)
                if sum(1 for o in ornek if f" {kod} " in o) < 4:
                    ornek.append(f"r{t} {kod} [{ayar} | smin {smin} oran {oran} caplar {cs}] {k}: {msg}")
        sessiz_kiris += len(sk)
        print(f"r{t}: {s['kiris']} kiris, sessiz {len(sk)}", flush=True)
    print(f"\nTOPLAM {kiris} kiris, sessiz hatali kiris {sessiz_kiris} (%{100 * sessiz_kiris / max(kiris, 1):.2f}), "
          f"cokme {say['COKME']}, cikti hatasi {say['CIKTI_HATA']}")
    for (k, v) in sorted(((k, v) for k, v in say.items() if isinstance(k, tuple)), key=lambda x: x[0]):
        print(f"  {k[0]:18s} {'SESSIZ' if k[1] else 'bayrakli':8s} {v}")
    print("\n".join(ornek[:40]))


if __name__ == "__main__":
    main()
