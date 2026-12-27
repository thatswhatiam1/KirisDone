"""KirisDone ACILIM (csv/donatilar.csv) ile DONE (done-listesi.xlsx) uyum denetcisi.

Kullanici (2026-10-10): "acilim ile done excel uyumlu olmali, uyumsuzluklar gozlemledim".
Bagimsiz okuma: KirisDone kodu kullanilmaz; yalniz ciktilari okunur.

Denetimler (kiris / mesnet basina):
  K  done-listesi <-> csv/kirisler.csv ayni sayilar mi (montaj, alt, govde, ciroz)
  M  acilimda kirisin ORTA bolgesinde montaj adedi/capi = done montaj
  A  acilimda kirisin ORTA bolgesinde alt adedi/capi = done alt
  I  acilimda mesnetteki ilave = done ilave (sol kirisin J'si / sag kirisin I'si)
  T  mesnet ustu: acilimdaki montaj+ilave alani >= done need (mm2)
  E  etriyeler.csv ciroz = done ciroz
  S  "ekler sasirtmali" yazan gruplarin ek yerleri gercekten kaymis mi
  B  bindirme / uc kenetlenme boylari (Ø cinsinden) - bilgi

Kullanim: python acilim_done_uyum.py <KirisDone cikti klasoru> [--kat Story1] [--ayrinti 20]
"""
import argparse
import csv
import math
import os
import sys
from collections import Counter, defaultdict

import openpyxl

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

TOL = 0.02  # m


def oku_csv(yol):
    with open(yol, encoding="utf-8-sig") as f:
        return list(csv.DictReader(f))


def sayi(v):
    try:
        x = float(v)
        return None if math.isnan(x) else x
    except (TypeError, ValueError):
        return None


def alan(adet, cap):
    return adet * math.pi * cap * cap / 4.0


def done_oku(yol):
    wb = openpyxl.load_workbook(yol, read_only=True, data_only=True)
    s = list(wb["Done"].iter_rows(values_only=True))
    ix = {k: i for i, k in enumerate(s[0])}
    d = {}
    for r in s[1:]:
        if r[ix["Story"]] is None:
            continue
        d[(r[ix["Story"]], str(r[ix["Beam"]]))] = {k: r[i] for k, i in ix.items()}
    return d


def kapsayan(cubuklar, x):
    return [c for c in cubuklar if c["x0"] - TOL <= x <= c["x1"] + TOL]


def orta_durum(cubuklar, x0, x1):
    """Kirisin orta %40'inda 9 noktada adet; ek bindirmesi sayiyi sisirmesin diye EN KUCUK alinir."""
    en = None
    for k in range(9):
        x = x0 + (x1 - x0) * (0.3 + 0.4 * k / 8)
        cs = kapsayan(cubuklar, x)
        # bindirme bolgesinde ayni grubun iki parcasi ust uste: grup basina BIR kez say
        gor, n = set(), 0
        for c in cs:
            g = ("A" if "grup A" in c["acik"] else "B" if "grup B" in c["acik"] else None)
            k = (c["ait"], g) if g and "parca" in c["acik"] else id(c)
            if k in gor:
                continue
            gor.add(k)
            n += c["adet"]
        caplar = tuple(sorted({c["cap"] for c in cs}))
        if en is None or n < en[0]:
            en = (n, caplar)
    return en


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("klasor")
    ap.add_argument("--kat")
    ap.add_argument("--ayrinti", type=int, default=15)
    a = ap.parse_args()

    done = done_oku(os.path.join(a.klasor, "done-listesi.xlsx"))
    kir = oku_csv(os.path.join(a.klasor, "csv", "kirisler.csv"))
    diz = {r["dizi_id"]: r for r in oku_csv(os.path.join(a.klasor, "csv", "diziler.csv"))}
    don = oku_csv(os.path.join(a.klasor, "csv", "donatilar.csv"))
    etr = oku_csv(os.path.join(a.klasor, "csv", "etriyeler.csv"))

    cub = defaultdict(lambda: defaultdict(list))  # dizi -> rol -> cubuklar
    for r in don:
        cub[r["dizi_id"]][r["rol"]].append({
            "adet": int(float(r["adet"])), "cap": int(float(r["cap_mm"])),
            "x0": float(r["x_bas_m"]), "x1": float(r["x_son_m"]),
            "acik": r["aciklama"], "ait": r["ait_oldugu"]})

    etr_ciroz = defaultdict(set)
    for r in etr:
        etr_ciroz[(r["kat"], r["kiris"])].add(int(float(r["ciroz_adedi"])))

    bul = defaultdict(list)  # kod -> mesajlar
    sayac = Counter()
    kat_dizi = defaultdict(list)
    for r in kir:
        if a.kat and r["kat"] != a.kat:
            continue
        kat_dizi[r["dizi_id"]].append(r)

    for dz, kl in kat_dizi.items():
        kl.sort(key=lambda r: int(r["sira"]))
        dugum = [float(x) for x in diz[dz]["dugumler_m"].split()]
        c = cub[dz]
        for r in kl:
            kat, b = r["kat"], r["kiris"]
            d = done.get((kat, b))
            sayac["kiris"] += 1
            if d is None:
                bul["K"].append(f"{kat}/{b}: done-listesinde yok")
                continue
            # K: done <-> kirisler.csv
            for alan_ad in ("montaj_adet", "montaj_cap", "alt_adet", "alt_cap", "govde_adet", "govde_cap", "ciroz_adedi"):
                v1, v2 = sayi(d.get(alan_ad)), sayi(r.get(alan_ad))
                if (v1 or 0) != (v2 or 0):
                    bul["K"].append(f"{kat}/{b}: {alan_ad} done {v1} <> kirisler.csv {v2}")
            x0, x1 = float(r["x0_dizi_m"]), float(r["x1_dizi_m"])
            # M, A
            for rol, ad, cp in (("montaj", "montaj_adet", "montaj_cap"), ("alt", "alt_adet", "alt_cap")):
                n, caplar = orta_durum(c[rol], x0, x1)
                bek_n, bek_c = int(sayi(d[ad]) or 0), int(sayi(d[cp]) or 0)
                if n != bek_n or (bek_n and caplar != (bek_c,)):
                    bul[rol[0].upper()].append(
                        f"{kat}/{b}: {rol} done {bek_n}Ø{bek_c} <> acilim {n}Ø{'/'.join(map(str, caplar)) or '-'}")
            # E
            ec = etr_ciroz.get((kat, b), set())
            if ec and ec != {int(sayi(d["ciroz_adedi"]) or 0)}:
                bul["E"].append(f"{kat}/{b}: ciroz done {d['ciroz_adedi']} <> etriyeler.csv {sorted(ec)}")

        # I, T: mesnet basina
        for k, xm in enumerate(dugum):
            sol = kl[k - 1] if k - 1 >= 0 and k - 1 < len(kl) else None
            sag = kl[k] if k < len(kl) else None
            beklenen = []  # (kiris, uc, adet, cap, need)
            for r, sagda in ((sol, False), (sag, True)):
                if r is None:
                    continue
                d = done.get((r["kat"], r["kiris"]))
                if d is None:
                    continue
                ters = r.get("ters") == "1"
                uc = ("J" if not ters else "I") if not sagda else ("I" if not ters else "J")
                n = int(sayi(d.get(f"ilave_adet_{uc}")) or 0)
                cp = int(sayi(d.get(f"ilave_cap_{uc}")) or 0)
                need = sayi(d.get(f"need_{uc}_mm2")) or 0.0
                beklenen.append((r["kiris"], uc, n, cp, need))
            if not beklenen:
                continue
            sayac["mesnet"] += 1
            ilv = kapsayan(c["ilave"], xm)
            n_ac = sum(x["adet"] for x in ilv)
            a_ac = sum(alan(x["adet"], x["cap"]) for x in ilv)
            ac_txt = "+".join(f"{x['adet']}Ø{x['cap']}" for x in ilv) or "-"
            bek_txt = ", ".join(f"{bk}.{u} {n}Ø{cp}" if n else f"{bk}.{u} -" for bk, u, n, cp, _ in beklenen)
            a_bek = max(alan(n, cp) for _, _, n, cp, _ in beklenen)
            if (a_bek > 0) != (a_ac > 0) or a_ac + 1 < a_bek:
                bul["I"].append(f"{kl[0]['kat']}/{dz} mesnet {k + 1} (x={xm:.2f}): done [{bek_txt}] <> acilim {ac_txt}")
            mon = kapsayan(c["montaj"], xm)
            a_ust = a_ac + sum(alan(x["adet"], x["cap"]) for x in mon)
            need = max(nd for *_, nd in beklenen)
            if a_ust + 1 < need:
                bul["T"].append(f"{kl[0]['kat']}/{dz} mesnet {k + 1} (x={xm:.2f}): ust {a_ust:.0f} mm2 < need {need:.0f} mm2 "
                                f"(montaj {'+'.join(str(x['adet']) + 'Ø' + str(x['cap']) for x in mon)}, ilave {ac_txt})")

        # S, B: ek yerleri
        for rol in ("montaj", "alt"):
            gruplar = defaultdict(list)
            for x in c[rol]:
                g = "A" if "grup A" in x["acik"] else "B" if "grup B" in x["acik"] else None
                if g and x["ait"].count("..") == 1:
                    gruplar[(x["ait"], g)].append(x)
            for (ait, g), xs in gruplar.items():
                xs.sort(key=lambda x: x["x0"])
                for p, q in zip(xs, xs[1:]):
                    lap = p["x1"] - q["x0"]
                    sayac[f"bindirme_{rol}"] += 1
                    sayac[f"bindirme_{rol}_{round(lap * 1000 / p['cap'])}Ø"] += 1
            for ait in {k[0] for k in gruplar}:
                ga = sorted(round(x["x0"], 2) for x in gruplar.get((ait, "A"), [])[1:])
                gb = sorted(round(x["x0"], 2) for x in gruplar.get((ait, "B"), [])[1:])
                if ga and gb and set(ga) & set(gb):
                    bul["S"].append(f"{kl[0]['kat']}/{dz} {rol} {ait}: 'ekler sasirtmali' ama A ve B ekleri ayni yerde "
                                    f"({len(set(ga) & set(gb))}/{len(ga)} ek)")
        # uc kenetlenme
        if dugum:
            for x in c["montaj"] + c["alt"]:
                for uc_x, ucd in ((x["x0"], dugum[0]), (x["x1"], dugum[-1])):
                    if abs(uc_x - ucd) < 3.0 and ("bas ucta" in x["acik"] or "son ucta" in x["acik"]):
                        boy = abs(uc_x - ucd) * 1000 / x["cap"]
                        sayac[f"uc_{round(boy)}Ø"] += 1

    print(f"Denetlenen: {sayac['kiris']} kiris, {sayac['mesnet']} mesnet")
    adlar = {"K": "done <-> kirisler.csv", "M": "montaj adedi/capi (orta)", "A": "alt adedi/capi (orta)",
             "I": "mesnet ilavesi", "T": "mesnet ustu alan < ihtiyac", "E": "ciroz (etriyeler.csv)",
             "S": "sasirtmali denen ekler ayni yerde"}
    for kod, ad in adlar.items():
        print(f"\n[{kod}] {ad}: {len(bul[kod])}")
        for m in bul[kod][: a.ayrinti]:
            print("   " + m)
    print("\nBindirme boylari (Ø):", {k[len('bindirme_'):]: v for k, v in sorted(sayac.items()) if k.startswith("bindirme_") and "Ø" in k})
    print("Uc kenetlenme (dizi ucundaki cubugun dugum otesi boyu, Ø):", {k[3:]: v for k, v in sorted(sayac.items()) if k.startswith("uc_")})
    return 1 if any(bul[k] for k in "KMAIT") else 0


if __name__ == "__main__":
    sys.exit(main())
