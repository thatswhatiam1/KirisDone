"""
ELLE SECIM (2. sayfa) SINAMASI: kullanicinin "Done duzenle" sekmesinde yapacagi secimler
done-elle.csv olarak verilir; program yeniden kosulur ve secimin BUTUN ciktilara
yansidigi denetlenir:

  1. done satiri (DoneRow)        - montaj / alt / ilave I-J / govde
  2. acilim cubuk listesi          - aciklik ortasindaki montaj ve alt, mesnetteki ilave
  3. DONE paftasi (DXF)            - "MONTAJ nØd", "ALT nØd"
  4. kesit cizimleri (acilim DXF)  - "Ust : nØd + nØd ilave" (I ve J ucu)
  5. Excel done listesi            - montaj_adet / montaj_cap / ...

Secim UYGULANMAMISSA bayrakta "UYGULANMADI" yazmali (ETABS alti); yazmiyorsa HATA.
Ayrica bagimsiz denetci (denetci.py) elle cozum uzerinde de sessiz hata aramali.

Kullanim: python elle.py <model.xlsx> <klasor> [tohum]
"""
import json
import math
import os
import random
import re
import subprocess
import sys
from collections import Counter, defaultdict

import ezdxf
import openpyxl

BURASI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, BURASI)
import denetci  # noqa: E402
from matris import KOSUCU  # noqa: E402

CAPLAR = [14, 16, 20, 22, 25, 28, 32, 36, 40]
PAS, ETR, SMIN = 25.0, 10.0, 50.0


def alan(n, d):
    return n * math.pi * d * d / 400.0


def sira(n, d, bw):
    kap = denetci.bir_sirada(bw, d, SMIN)
    return math.ceil(n / kap)


def kos(model, js, cikti, ovr=None):
    env = dict(os.environ, CIKTI=cikti, AYAR="", PARAM="")
    if ovr:
        env["OVR"] = ovr
    p = subprocess.run([KOSUCU, model, js], env=env, capture_output=True, text=True, timeout=900)
    if p.returncode != 0:
        raise RuntimeError(p.stdout + p.stderr)
    return json.load(open(js))


def secimler_uret(d, rnd, oran=0.5):
    """Kullanici gibi davran: arayuzun YESIL gosterdigi (ETABS ustu, sigan) secimleri yap."""
    kir = {(r["Story"], r["Beam"]): r for r in d["kiris"] if r["ma"] > 0 and r["aa"] > 0}
    ov = defaultdict(dict)
    tur = Counter()

    def sigar(n, c, bw):
        return sira(n, c, bw) <= 2

    # dizi komsulari: (kat, kiris, uc) -> [(komsu, komsu ucu)]
    komsu = defaultdict(list)
    for dz in d["dizi"]:
        ac = dz["Aciklik"]
        for i in range(len(ac) - 1):
            a, b = ac[i], ac[i + 1]
            ua = "I" if a["Ters"] else "J"         # a'nin sag ucu
            ub = "J" if b["Ters"] else "I"         # b'nin sol ucu
            komsu[(dz["Story"], a["Beam"], ua)].append((b["Beam"], ub))
            komsu[(dz["Story"], b["Beam"], ub)].append((a["Beam"], ua))

    for k, r in kir.items():
        if rnd.random() > oran or (k in ov and ov[k]):
            continue
        bw = r["bw"]
        secenek = ["montaj", "alt", "ilave", "ilave_kaldir", "govde", "cok_adet"]
        t = rnd.choice(secenek)
        ma, mc, aa, ac = int(r["ma"]), int(r["mc"]), int(r["aa"]), int(r["ac"])
        if t == "montaj":
            buyuk = [c for c in CAPLAR if c > mc and sigar(ma, c, bw)]
            if buyuk:
                ov[k].update(montaj=(ma, buyuk[0]))
        elif t == "alt":
            buyuk = [c for c in CAPLAR if c > ac and sigar(aa, c, bw)]
            if buyuk:
                ov[k].update(alt=(aa, buyuk[0]))
        elif t == "ilave":
            for uc in ("I", "J"):
                n, c = r["ia" + uc.lower()], r["ic" + uc.lower()]
                if n and n > 1:
                    gerek = alan(n, c)
                    for c2 in CAPLAR:
                        if c2 <= c:
                            continue
                        n2 = math.ceil(gerek / alan(1, c2) - 1e-9)
                        if n2 < n:
                            ov[k]["ilave" + uc] = (n2, c2)
                            break
        elif t == "ilave_kaldir":
            # arayuzdeki "Ilave koyma": montaji ucun (ve komsunun) talebini karsilayacak kadar buyut
            for uc in ("I", "J"):
                if not (r["ia" + uc.lower()] and r["ia" + uc.lower()] > 0):
                    continue
                talep = max(r["asTopI"] if uc == "I" else r["asTopJ"], r["asTopM"])
                komsular = [(kir.get((k[0], b)), u) for b, u in komsu.get((k[0], k[1], uc), [])]
                komsular = [(o, u) for o, u in komsular if o is not None]
                for o, u in komsular:
                    talep = max(talep, o["asTopI"] if u == "I" else o["asTopJ"], o["asTopM"])
                yeni = None
                for c in CAPLAR:
                    n = max(ma, math.ceil(talep / alan(1, c) - 1e-9))
                    if alan(n, c) >= talep and sigar(n, c, bw) and all(sigar(n, c, o["bw"]) for o, _ in komsular):
                        yeni = (n, c)
                        break
                if yeni is None or any((o["Story"], o["Beam"]) in ov for o, _ in komsular):
                    continue          # komsuya baska secim yapilmis - catismasin
                ov[k]["montaj"] = yeni
                ov[k]["ilave" + uc] = (0, 14)
                for o, u in komsular:
                    ko = (o["Story"], o["Beam"])
                    ov[ko]["montaj"] = yeni
                    ov[ko]["ilave" + u] = (0, 14)
                tur["ilave_kaldir_komsulu" if komsular else "ilave_kaldir"] += 0
                break
        elif t == "govde":
            if r["ga"] and r["ga"] > 0:
                buyuk = [c for c in [12, 14, 16, 20] if c > r["gc"]]
                if buyuk:
                    ov[k].update(govde=(int(r["ga"]), buyuk[0]))
        elif t == "cok_adet":
            # 12'den fazla cubuk (eskiden matris 12'de tikaniyordu)
            for c in (14, 16):
                kap = denetci.bir_sirada(bw, c, SMIN)
                n = min(2 * kap, 25)
                if n > 12 and alan(n, c) >= alan(ma, mc):
                    ov[k].update(montaj=(n, c), alt=(max(n, aa) if sigar(max(n, aa), c, bw) else n, c))
                    break
        if k in ov and ov[k]:
            tur[t] += 1
    return {k: v for k, v in ov.items() if v}, tur


def csv_yaz(ov, yol):
    bas = "kat,kiris,montaj_adet,montaj_cap,alt_adet,alt_cap,govde_adet,govde_cap,ilave_adet_I,ilave_cap_I,ilave_adet_J,ilave_cap_J"
    satir = [bas]
    for (kat, kiris), v in ov.items():
        def g(rol):
            return v.get(rol, ("", ""))
        alanlar = [kat, kiris, *g("montaj"), *g("alt"), *g("govde"), *g("ilaveI"), *g("ilaveJ")]
        satir.append(",".join(str(x) for x in alanlar))
    open(yol, "w", encoding="utf-8-sig").write("\r\n".join(satir) + "\r\n")


def dxf_metin(yol):
    if not os.path.exists(yol):
        return []
    return [(e.dxf.layer, e.dxf.text) for e in ezdxf.readfile(yol).modelspace().query("TEXT")]


def done_paftasi(cikti, kat):
    """DONE paftasi: etiket -> sonraki MONTAJ / ALT yazilari."""
    sonuc, ad = {}, None
    for kat_, t in dxf_metin(os.path.join(cikti, f"DONE_{kat}.dxf")):
        if kat_ == "DONE_ETIKET":
            ad = t.split(" ")[0]
            sonuc[ad] = {}
        elif ad and kat_ in ("DONE_MONTAJ", "DONE_ALT", "DONE_GOVDE") and kat_ not in sonuc[ad]:
            sonuc[ad][kat_] = t
    return sonuc


def kesitler(cikti, kat):
    """Kesit yazilari: (ad, uc) -> {'ust': ..., 'alt': ...}."""
    sonuc, anahtar = {}, None
    for kat_, t in dxf_metin(os.path.join(cikti, f"ACILIM_{kat}.dxf")):
        if kat_ != "KESIT_YAZI":
            continue
        m = re.match(r"^[A-Z]+-[A-Z]+\s+(\S+) \(.*\)\s+([IJ]) ucu", t)
        if m:
            anahtar = (m.group(1), m.group(2))
            sonuc[anahtar] = {}
        elif anahtar and t.startswith("Ust :"):
            sonuc[anahtar]["ust"] = t
        elif anahtar and t.startswith("Alt :"):
            sonuc[anahtar]["alt"] = t
    return sonuc


def denetle(model, d0, d1, ov, cikti):
    hata = []
    red = 0
    k1 = {(r["Story"], r["Beam"]): r for r in d1["kiris"]}
    ac_dizi = {}
    for dz in d1["dizi"]:
        for i, a in enumerate(dz["Aciklik"]):
            ac_dizi[(dz["Story"], a["Beam"])] = (dz, i, a)
    pafta, kesit = {}, {}
    xls = {}
    wb = openpyxl.load_workbook(os.path.join(cikti, "done-listesi.xlsx"), read_only=True)
    ws = wb["Done"]
    rows = list(ws.iter_rows(values_only=True))
    bas = rows[0]
    for r in rows[1:]:
        xls[(r[0], r[1])] = dict(zip(bas, r))

    for k, v in ov.items():
        r = k1.get(k)
        if r is None:
            hata.append(f"{k}: sonucta yok")
            continue
        flags = r["Flags"] or ""
        uyg = "UYGULANMADI" in flags
        kat, ad = k[0], r["UniqueName"]
        if kat not in pafta:
            pafta[kat] = done_paftasi(cikti, kat)
            kesit[kat] = kesitler(cikti, kat)
        for rol, (n, c) in v.items():
            if rol == "montaj":
                ok = (r["ma"], r["mc"]) == (n, c)
            elif rol == "alt":
                ok = (r["aa"], r["ac"]) == (n, c)
            elif rol == "govde":
                ok = (r["ga"], r["gc"]) == (n, c)
            else:
                u = rol[-1].lower()
                na, nc = r["ia" + u], r["ic" + u]
                ok = (na <= 0 or na < -9999) if n == 0 else (na, nc) == (n, c)
            if not ok:
                if uyg:
                    red += 1
                else:
                    gercek = {"montaj": (r["ma"], r["mc"]), "alt": (r["aa"], r["ac"]), "govde": (r["ga"], r["gc"])}.get(
                        rol, (r["ia" + rol[-1].lower()], r["ic" + rol[-1].lower()]))
                    hata.append(f"{k} {rol}: secilen {n}O{c}, done satiri {gercek} - bayrakta UYGULANMADI yok | {flags[:160]}")
                continue

            # --- cizimler ---
            if rol in ("montaj", "alt") and k in ac_dizi:
                dz, i, a = ac_dizi[k]
                orta = (a["X0"] + a["X1"]) / 2
                # bindirmeli gruplar (A/B) ayni aciklikta ust uste gelebilir: her grup bir kez sayilir
                grup = {}
                for b in dz["Cubuk"]:
                    if b["Rol"] == rol and b["XBas"] <= orta <= b["XSon"]:
                        grup[(b["Grup"], b["Cap"])] = b["Adet"]
                var = Counter()
                for (g, cap), adet in grup.items():
                    var[cap] += adet
                var = [(adet, cap) for cap, adet in var.items()]
                if (n, c) not in var:
                    hata.append(f"{k} {rol} {n}O{c}: acilimda aciklik ortasinda {var}")
            if rol.startswith("ilave") and k in ac_dizi:
                dz, i, a = ac_dizi[k]
                sol = (rol == "ilaveI") != a["Ters"]
                mesnet = f"mesnet {i + 1}" if sol else f"mesnet {i + 2}"
                var = [(b["Adet"], b["Cap"]) for b in dz["Cubuk"] if b["Rol"] == "ilave" and b["AciklikAd"] == mesnet]
                if n == 0 and var:
                    hata.append(f"{k} {rol} kaldirildi ama acilimda {mesnet}: {var}")
                if n > 0 and (n, c) not in var:
                    hata.append(f"{k} {rol} {n}O{c}: acilimda {mesnet}: {var}")
            p = pafta[kat].get(ad, {})
            if rol == "montaj" and f"MONTAJ {n}%%c{c}" not in p.get("DONE_MONTAJ", ""):
                hata.append(f"{k} montaj {n}O{c}: DONE paftasi '{p.get('DONE_MONTAJ')}'")
            if rol == "alt" and f"ALT {n}%%c{c}" not in p.get("DONE_ALT", ""):
                hata.append(f"{k} alt {n}O{c}: DONE paftasi '{p.get('DONE_ALT')}'")
            if rol == "montaj":
                for uc in ("I", "J"):
                    ks = kesit[kat].get((ad, uc), {})
                    if not ks.get("ust", "").startswith(f"Ust : {n}%%c{c}"):
                        hata.append(f"{k} montaj {n}O{c}: kesit {uc} '{ks.get('ust')}'")
            if rol.startswith("ilave"):
                uc = rol[-1]
                ks = kesit[kat].get((ad, uc), {}).get("ust", "")
                if n == 0 and "ilave" in ks:
                    hata.append(f"{k} {rol} kaldirildi ama kesit '{ks}'")
                if n > 0 and f"{n}%%c{c} ilave" not in ks:
                    hata.append(f"{k} {rol} {n}O{c}: kesit '{ks}'")
            x = xls.get(k, {})
            if rol == "montaj" and (x.get("montaj_adet"), x.get("montaj_cap")) != (n, c):
                hata.append(f"{k} montaj: Excel {(x.get('montaj_adet'), x.get('montaj_cap'))}")
            if rol == "alt" and (x.get("alt_adet"), x.get("alt_cap")) != (n, c):
                hata.append(f"{k} alt: Excel {(x.get('alt_adet'), x.get('alt_cap'))}")
    return hata, red


def main():
    model, klasor = sys.argv[1], sys.argv[2]
    tohum = int(sys.argv[3]) if len(sys.argv) > 3 else 1
    os.makedirs(klasor, exist_ok=True)
    ad = os.path.basename(model)[:-5]
    d0 = kos(model, os.path.join(klasor, ad + "-0.json"), os.path.join(klasor, ad + "-c0"))
    ov, tur = secimler_uret(d0, random.Random(tohum))
    csv = os.path.join(klasor, ad + "-elle.csv")
    csv_yaz(ov, csv)
    cikti = os.path.join(klasor, ad + "-c1")
    js1 = os.path.join(klasor, ad + "-1.json")
    d1 = kos(model, js1, cikti, csv)
    hata, red = denetle(model, d0, d1, ov, cikti)
    sd = denetci.denetle(model, js1, {"caplar": CAPLAR + [12]})
    sessiz = [(kod, k, m) for kod, k, ss, m in sd["bulgu"] if ss]
    secim = sum(len(v) for v in ov.values())
    print(f"{ad}: {len(ov)} kiriste {secim} elle secim {dict(tur)}; uygulanmayan (bayrakli) {red}; "
          f"YANSIMA HATASI {len(hata)}; sessiz denetci bulgusu {len(sessiz)}; cikti hatasi {len(d1.get('cikti_hata') or [])}")
    for h in hata[:12]:
        print("   ", h)
    for s in sessiz[:6]:
        print("    DENETCI", s)
    return len(hata) + len(sessiz)


if __name__ == "__main__":
    sys.exit(1 if main() else 0)
