"""
BAGIMSIZ DENETCI: KirisDone'un JSON ciktisini, modelin HAM ETABS tablolarina ve
genel kurallara karsi kontrol eder. Programin kendi hesabini KULLANMAZ (ETABS talebi
xlsx'ten okunur, siralar / araliklar / P-M / kesme yeniden hesaplanir).

Her bulgu iki turdur:
  BAYRAKLI - program sorunu biliyor ve kullaniciya soyluyor (uyari var)
  SESSIZ   - program sorunu soylemiyor: GERCEK HATA

Kullanim: python denetci.py <model.xlsx> <sonuc.json> [ayar-json]
"""
import json
import math
import re
import sys
from collections import Counter, defaultdict

import openpyxl

PAS, ETR = 25.0, 10.0
FCK, FYK = 30.0, 420.0
TOL = 1e-3            # cm2


def alan(n, d):
    """n adet O d cubugun alani (cm2)."""
    if n is None or d is None or n <= 0 or d <= 0:
        return 0.0
    return n * math.pi * d * d / 400.0


def bir_sirada(bw, d, smin):
    """bw genisliginde, O d icin bir siraya sigan en cok cubuk (net aralik >= max(d, smin))."""
    net = bw - 2 * (PAS + ETR)
    s = max(d, smin, 25.0)
    return max(1, int((net + s + 1e-6) // (d + s)))


def tek_siraya_sigar(bw, caplar, smin):
    """Farkli capli cubuklar tek siraya sigar mi: toplam cap + (n-1) x max(en kalin cap, smin, 25) <= net."""
    net = bw - 2 * (PAS + ETR)
    bosluk = max(max(caplar), smin, 25.0)
    return sum(caplar) + (len(caplar) - 1) * bosluk <= net + 0.5


def sayi(x):
    return None if x is None or x <= -999998 else x


# ----------------------------------------------------------------------------- ham ETABS
def ham_oku(yol):
    import os, pickle
    ob = yol + ".ham2.pkl"
    if os.path.exists(ob) and os.path.getmtime(ob) > os.path.getmtime(yol):
        return pickle.load(open(ob, "rb"))
    sonuc = _ham_oku(yol)
    pickle.dump(sonuc, open(ob, "wb"))
    return sonuc


def _ham_oku(yol):
    wb = openpyxl.load_workbook(yol, read_only=True)
    talep = defaultdict(dict)                      # uniq -> yer -> (AsTop cm2, AsBot cm2)
    ws = next(w for w in wb.worksheets if w.title.startswith("Conc Bm Flx"))
    for r in ws.iter_rows(min_row=4, values_only=True):
        talep[str(r[2])][r[4]] = (float(r[7] or 0) / 100.0, float(r[10] or 0) / 100.0)
    kuvvet = defaultdict(list)                     # uniq -> [(sta, P, V2, M3)]
    kesme = defaultdict(lambda: defaultdict(dict)) # uniq -> sta -> komb -> V2
    ws = wb["Element Forces - Beams"]
    for r in ws.iter_rows(min_row=4, values_only=True):
        kuvvet[str(r[2])].append((float(r[6]), float(r[7]), float(r[8]), float(r[12])))
        kesme[str(r[2])][float(r[6])][r[3]] = float(r[8])
    return talep, kuvvet, {u: dict(v) for u, v in kesme.items()}


# ----------------------------------------------------------------------------- P-M (lif yontemi)
def pm_kapasite(b, h, cubuklar, N_kN, pozitif):
    """Sabit N'de moment kapasitesi (kNm), lif yontemi + esdeger blok. cubuklar: [(y ustten mm, As mm2)].
    pozitif=True: ust basinc. Programdan bagimsiz: tarafsiz eksen bisection ile bulunur."""
    fcd, fyd = FCK / 1.5, FYK / 1.15
    k1 = min(max(0.85 - 0.006 * (FCK - 25), 0.70), 0.85)
    cub = cubuklar if pozitif else [(h - y, a) for y, a in cubuklar]

    def ic_kuvvet(c):
        a = min(k1 * c, h)
        n = 0.85 * fcd * b * a
        m = n * (h / 2 - a / 2)
        for y, As in cub:
            eps = 0.003 * (c - y) / c
            sig = max(-fyd, min(fyd, 200000 * eps))
            if y < a:
                sig -= 0.85 * fcd
            n += sig * As
            m += sig * As * (h / 2 - y)
        return n / 1000.0, m / 1e6

    lo, hi = 1e-3, 50 * h
    n_lo, _ = ic_kuvvet(lo)
    n_hi, _ = ic_kuvvet(hi)
    if N_kN < n_lo or N_kN > n_hi:
        return 0.0
    for _ in range(80):
        mid = (lo + hi) / 2
        if ic_kuvvet(mid)[0] < N_kN:
            lo = mid
        else:
            hi = mid
    return max(ic_kuvvet((lo + hi) / 2)[1], 0.0)


# ----------------------------------------------------------------------------- denetim
KONTROLLER = {
    # kod: (aciklama, bayrak sayilan kaliplar)
    "ETABS_UST_I": ("I mesnedi ust donati < ETABS", r"ETABS ALTINDA|SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|UYGULANMADI|YETMIYOR"),
    "ETABS_UST_J": ("J mesnedi ust donati < ETABS", r"ETABS ALTINDA|SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|UYGULANMADI|YETMIYOR"),
    "ETABS_UST_M": ("aciklik ust (montaj) < ETABS", r"ETABS ALTINDA|SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|UYGULANMADI|YETMIYOR"),
    "ETABS_ALT": ("alt donati < ETABS (en buyuk)", r"ETABS ALTINDA|SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|UYGULANMADI|YETMIYOR"),
    "SIGMA_MONTAJ": ("montaj bildirilen sira sayisina sigmiyor", r"SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|DELINDI"),
    "SIGMA_ALT": ("alt bildirilen sira sayisina sigmiyor", r"SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|DELINDI"),
    "SIGMA_MESNET": ("mesnet ustu (montaj+ilave) bildirilen siraya sigmiyor", r"SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|DELINDI"),
    "IKINCI_SIRA": ("ikinci sira yasakken iki sira", r"SIGMIYOR -|MESNET ILAVESI . SIGMIYOR|DELINDI"),
    "ARALIK_GENIS": ("tek sirada net aralik > 200 mm", r"$^"),
    "AZ_CUBUK": ("ust ya da alt < 2 cubuk", r"$^"),
    "CAP_LISTE": ("cap izinli listede degil", r"ELLE"),
    "RHO_MAX": ("mesnet ust donati orani > %2 (TBDY 7.4.2.4)", r"7\.4\.2\.4 ASILDI|KESIT BUYUTULMELI"),
    "MESNET_ALT": ("mesnette alt < ust/2 (TBDY 7.4.2.3)", r"MESNET ALTI DONATISI YETERSIZ"),
    "SUREKLI_UST": ("montaj < oran x mesnet ustu (ayar)", r"SUREKLI UST DONATI YETERSIZ"),
    "GOVDE_YOK": ("h > 600 mm ve govde donatisi yok", r"GOVDE"),
    "NAN": ("anahtar alan bos / NaN", r"SIGMIYOR|YETMIYOR|CAPI YETERSIZ"),
    "KESME_VR": ("kesme: Ve > Vr", r"kapasite yetersiz|Vmax ASILDI|GEVREK|KESIT BUYUTULMELI"),
    "KESME_VR_HESAP": ("kesme: programin Vr'si bagimsiz hesaptan >%8 fazla", r"$^"),
    "KESME_VC0": ("sarilma: Ve > Vr, deprem kesmesi baskinsa Vc = 0 (TBDY 7.4.5.3, ham kuvvetten)",
                  r"kapasite yetersiz|Vmax ASILDI|GEVREK|KESIT BUYUTULMELI"),
    "KESME_VMAX": ("Ve > min(0.22 fcd, 0.85 kok fck) bw d (TBDY 7.4.5.2, ham kuvvetten)", r"Vmax ASILDI"),
    "RHO_MIN": ("montaj ya da alt orani < 0.8 fctd/fyd (TBDY 7.4.2.1)", r"7\.4\.2\.1 SAGLANMADI"),
    "SARILMA_S": ("sarilma etriye araligi > min(h/4, 8Ø, 150)", r"etriye araligi s="),
    "ORTA_S": ("orta bolge etriye araligi > d/2", r"etriye araligi s="),
    "SARILMA_BOY": ("sarilma bolgesi < 2h", r"$^"),
    "KONSOL_KISA": ("konsola kisa kiris kurali uygulanmis", r"$^"),
    "KOL_ARALIK": ("dusey etriye kollari arasi > 350 mm", r"$^"),
    "IC_ETRIYE": ("4+ kol olabilirken ic etriye yok", r"$^"),
    "KOLON_GIBI_SINIF": ("N/(Ac fck) > 0.10 ama kolon gibi degil (ya da tersi)", r"$^"),
    "KOLON_S": ("kolon gibi: sarilma s > min(b/3, 150, 6Ø)", r"$^"),
    "YAN_ARALIK": ("kolon gibi: yan yuz cubuk araligi < 130 mm", r"$^"),
    "YAN_CAP": ("kolon gibi: yan yuz capi < egilme capi", r"$^"),
    "PM_YETERSIZ": ("bagimsiz P-M3 orani > 1.05", r"P-M3 YETERSIZ|KESIT YETERSIZ \(KOLON\)"),
    "PM_FARK": ("program P-M3 orani bagimsiz hesaptan cok farkli", r"$^"),
    "TALI_SINIF": ("uclari kolonsuz kiris tali sayilmamis (ya da tersi)", r"$^"),
    "KONSOL_SINIF": ("serbest uclu kiris konsol sayilmamis", r"$^"),
    "CUBUK_EKSIK": ("acilimdaki cubuk secilenden az (montaj/alt/ilave)", r"$^"),
    "ILAVE_BOY": ("ilave cubugu mesnetten ln/4'ten kisa", r"$^"),
    "KONSOL_TASMA": ("konsol serbest ucunda cubuk betondan disari tasiyor", r"$^"),
    "KONSOL_ILAVE": ("konsolda ilave kesildigi yerde montaj momenti tasimiyor", r"$^"),
}


def denetle(model_yol, sonuc_yol, ayar):
    talep, kuvvet, ham_kesme = ham_oku(model_yol)
    d = json.load(open(sonuc_yol))
    if d.get("hata"):
        return {"cokme": d["hata"][:300]}
    smin = ayar.get("smin", 50.0)
    oran = ayar.get("oran", 0.45)
    ikinci_yasak = ayar.get("ikinci_yasak", False)
    izinli = set(ayar.get("caplar", [12, 14, 16, 20, 22, 25, 28, 32]))
    ic_etriye_sart = ayar.get("ic_etriye", True)
    global FCK
    FCK = ayar.get("fck", 30.0)
    alt_oran = 0.30 if ayar.get("dts34") else 0.50

    # arayuzde kullaniciya SORULAN cap onerileri (bassiz kosumda kabul edilir) izinli sayilir
    for satir in d.get("log", []):
        if "ince caplarla uretilen secim benimsendi" in satir:      # arayuzde sorulan alternatif
            izinli |= {12, 14, 16, 18, 20, 22, 25, 26, 28, 30, 32}
        if "listesine eklendi" in satir:
            izinli |= {int(x) for x in re.findall(r"Ø(\d+)", satir)}

    bulgu = []      # (kod, kiris, sessiz, mesaj)

    def bul(kod, r, msg):
        kalip = KONTROLLER[kod][1]
        sessiz = not re.search(kalip, r["Flags"] or "", re.I)
        bulgu.append((kod, f'{r["Story"]}/{r["Beam"]}', sessiz, msg))

    for r in d["kiris"]:
        t = talep.get(r["UniqueName"], {})
        bw, h = sayi(r["bw"]), sayi(r["h"])
        ma, mc, aa, ac = sayi(r["ma"]), sayi(r["mc"]), sayi(r["aa"]), sayi(r["ac"])
        if None in (bw, h, ma, mc, aa, ac):
            bul("NAN", r, f"bw={bw} h={h} montaj={ma}O{mc} alt={aa}O{ac}")
            continue
        iai, ici = sayi(r["iai"]) or 0, sayi(r["ici"]) or 0
        iaj, icj = sayi(r["iaj"]) or 0, sayi(r["icj"]) or 0
        mont, alt_ = alan(ma, mc), alan(aa, ac)
        ustI, ustJ = mont + alan(iai, ici), mont + alan(iaj, icj)
        dd = h - PAS - ETR - mc / 2

        # 1) ETABS
        topI, topM, topJ = (t.get(k, (0, 0))[0] for k in ("End-I", "Middle", "End-J"))
        botMax = max((v[1] for v in t.values()), default=0)
        burU = max(sayi(r["burUst"]) or 0, 0)
        if ustI + TOL < topI * 0.999: bul("ETABS_UST_I", r, f"{ustI:.2f} < {topI:.2f} cm2")
        if ustJ + TOL < topJ * 0.999: bul("ETABS_UST_J", r, f"{ustJ:.2f} < {topJ:.2f} cm2")
        if mont + TOL < topM * 0.999: bul("ETABS_UST_M", r, f"{mont:.2f} < {topM:.2f} cm2")
        if alt_ + TOL < botMax * 0.999: bul("ETABS_ALT", r, f"{alt_:.2f} < {botMax:.2f} cm2")

        # 2) sigma ve aralik
        ms, asr = sayi(r["ms"]) or 1, sayi(r["asr"]) or 1
        if math.ceil(ma / bir_sirada(bw, mc, smin)) > ms:
            bul("SIGMA_MONTAJ", r, f"{ma:.0f}O{mc:.0f} bw={bw:.0f}: {math.ceil(ma / bir_sirada(bw, mc, smin))} sira > {ms:.0f}")
        if math.ceil(aa / bir_sirada(bw, ac, smin)) > asr:
            bul("SIGMA_ALT", r, f"{aa:.0f}O{ac:.0f} bw={bw:.0f}: {math.ceil(aa / bir_sirada(bw, ac, smin))} sira > {asr:.0f}")
        msira = sayi(r["msira"]) or ms
        for na, nc in ((iai, ici), (iaj, icj)):
            if na > 0:
                # montaj iki siraysa ilave alt siraya iner; tek siraysa once ayni siraya karisik yerlesim denenir
                if ms <= 1 and msira <= 1 and not tek_siraya_sigar(bw, [mc] * int(ma) + [nc] * int(na), smin):
                    bul("SIGMA_MESNET", r, f"{ma:.0f}O{mc:.0f}+{na:.0f}O{nc:.0f} bw={bw:.0f}: tek siraya sigmiyor, bildirilen 1 sira")
                elif msira > 1:
                    gerek = math.ceil(ma / bir_sirada(bw, mc, smin)) + math.ceil(na / bir_sirada(bw, nc, smin))
                    if gerek > msira:
                        bul("SIGMA_MESNET", r, f"{ma:.0f}O{mc:.0f}+{na:.0f}O{nc:.0f} bw={bw:.0f}: {gerek} sira > {msira:.0f}")
        if ikinci_yasak and (ms > 1 or asr > 1 or msira > 1):
            bul("IKINCI_SIRA", r, f"montaj {ms:.0f}, alt {asr:.0f}, mesnet {msira:.0f} sira")
        net = bw - 2 * (PAS + ETR)
        for n, c, ad in ((ma, mc, "montaj"), (aa, ac, "alt")):
            n1 = min(n, bir_sirada(bw, c, smin))
            if n1 >= 2 and (net - n1 * c) / (n1 - 1) > 200.5:
                bul("ARALIK_GENIS", r, f"{ad} {n:.0f}O{c:.0f} bw={bw:.0f}: net {(net - n1 * c) / (n1 - 1):.0f} mm")
        if ma < 2 or aa < 2:
            bul("AZ_CUBUK", r, f"montaj {ma}, alt {aa}")
        for c in (mc, ac, ici, icj):
            if c and c not in izinli:
                bul("CAP_LISTE", r, f"O{c}")

        # 3) TBDY oranlari
        rho = max(ustI, ustJ) * 100 / (bw * dd)
        if rho > 0.02 + 1e-4 and not r["KolonGibi"]:
            bul("RHO_MAX", r, f"rho = %{100 * rho:.2f}")
        uc_ust = max(ustI if r["UcTipiI"] != "serbest" else 0, ustJ if r["UcTipiJ"] != "serbest" else 0)
        if not r["TaliKiris"] and r["Konsol"] == "" and alt_ + TOL < alt_oran * uc_ust:
            bul("MESNET_ALT", r, f"alt {alt_:.2f} < {alt_oran * uc_ust:.2f}")
        if r["Konsol"] == "" and mont + TOL < oran * max(ustI, ustJ) - 0.5 * alan(1, mc):
            bul("SUREKLI_UST", r, f"montaj {mont:.2f} < {oran:.2f} x {max(ustI, ustJ):.2f}")
        if h > 600 and (sayi(r["ga"]) or 0) == 0:
            bul("GOVDE_YOK", r, f"h={h:.0f}")

        # 4) kesme - programin raporladigi bolgeler; Vr bagimsiz yeniden hesap
        for k in r["kesme"] or []:
            Ve, Vr = k["Ve"], k["Vr"]
            if Ve > Vr * 1.001 + 0.5:
                bul("KESME_VR", r, f'{k["Zone"]}: Ve {Ve:.0f} > Vr {Vr:.0f} kN ({k["Durum"]})')
            fctd = 0.35 * math.sqrt(FCK) / 1.5
            dk = h - PAS - ETR - 10
            Vc = 0.8 * 0.65 * fctd * bw * dk / 1000
            Asw = k["Kol"] * math.pi * k["PhiMm"] ** 2 / 4
            Vw = Asw / max(k["SMm"], 1) * (FYK / 1.15) * dk / 1000
            if Vr > 1.08 * (Vc + Vw) + 2:
                bul("KESME_VR_HESAP", r, f'{k["Zone"]}: program Vr {Vr:.0f} > bagimsiz {Vc + Vw:.0f} kN (kol {k["Kol"]}, s {k["SMm"]})')
        # 4b) sarilma bolgesi HAM kuvvetten: UDConS1 dusey, UDConS2 / UDConS3 = dusey ± deprem
        ham = ham_kesme.get(r["UniqueName"], {})
        bolge_kol = {k["Zone"]: k for k in r["kesme"] or []}
        dk = h - PAS - 2 * ETR
        if ham:
            x0, x1 = min(ham), max(ham)
            boy = min(2 * h / 1000, (x1 - x0) / 2)
            vmax = min(0.22 * FCK / 1.5, 0.85 * math.sqrt(FCK)) * bw * dk / 1000
            for x, v in sorted(ham.items()):
                ve = max(abs(v["UDConS2"]), abs(v["UDConS3"]))
                if ve > vmax * 1.001 + 0.5:
                    bul("KESME_VMAX", r, f"x={x:.2f}: Ve {ve:.0f} > Vmax {vmax:.0f} kN")
                k = bolge_kol.get("i" if x <= x0 + boy else "j" if x >= x1 - boy else "")
                if not k:
                    continue
                deprem = abs(v["UDConS2"] - v["UDConS3"]) / 2
                vc = 0 if deprem > 0.5 * (deprem + abs(v["UDConS1"])) + 1e-6 else 0.8 * 0.65 * 0.35 * math.sqrt(FCK) / 1.5 * bw * dk / 1000
                vw = k["Kol"] * math.pi * k["PhiMm"] ** 2 / 4 / k["SMm"] * (FYK / 1.15) * dk / 1000
                if ve > (vc + vw) * 1.001 + 0.5:
                    bul("KESME_VC0", r, f"x={x:.2f}: Ve {ve:.0f} > Vc {vc:.0f} + Vw {vw:.0f} kN (deprem {deprem:.0f}, dusey {v['UDConS1']:.0f})")
        romin = 0.8 * (0.35 * math.sqrt(FCK) / 1.5) / (FYK / 1.15)
        for ad, As, c in (("montaj", mont, mc), ("alt", alt_, ac)):
            if As * 100 / (bw * (h - PAS - ETR - c / 2)) < romin * 0.98:
                bul("RHO_MIN", r, f"{ad} {As * 100 / (bw * (h - PAS - ETR - c / 2)):.5f} < {romin:.5f}")
        for e in r["etriye"] or []:
            if e["Bolge"].startswith("sarilma"):
                lim = min(h / 4, 8 * min(mc, ac), 150)
                if r["KolonGibi"] and sayi(r["sSar"]):
                    lim = min(lim, sayi(r["sSar"]) + 1e-6)
                if e["AralikMm"] > lim + 0.5:
                    bul("SARILMA_S", r, f'{e["Bolge"]}: s={e["AralikMm"]} > {lim:.0f}')
                boy = (e["XSon"] - e["XBas"]) * 1000
                ln = (sayi(r["ln"]) or 0) * 1000
                if boy + 5 < min(2 * h, ln / 2) and r["Konsol"] == "":
                    bul("SARILMA_BOY", r, f'{e["Bolge"]}: {boy:.0f} mm < 2h={2 * h:.0f}')
            elif e["AralikMm"] > dd / 2 + 0.5:
                bul("ORTA_S", r, f'orta: s={e["AralikMm"]} > d/2={dd / 2:.0f}')

        if r["Konsol"] in ("I", "J") and r["KisaKiris"]:
            bul("KONSOL_KISA", r, f"ln={r['ln']} m, h={h:.0f} mm")

        # 5) enine duzen
        kx = sorted(r["kolX"] or [])
        if len(kx) >= 2:
            en = max(b - a for a, b in zip(kx, kx[1:]))
            if en > 350.5:
                bul("KOL_ARALIK", r, f"kollar {[round(x) for x in kx]}: {en:.0f} mm")
        if ic_etriye_sart and ma >= 4 and len(r["ic"] or []) == 0 and bir_sirada(bw, mc, smin) >= 4:
            bul("IC_ETRIYE", r, f"{ma:.0f} montaj, {len(kx)} kol, ic etriye yok")

        # 6) kolon gibi - siniflama ve kurallar (ham kuvvetten)
        Pmax = max((abs(P) for _, P, _, _ in kuvvet.get(r["UniqueName"], [])), default=0)
        noran = Pmax * 1000 / (bw * h * FCK)
        if (noran > 0.10 + 0.002) != bool(r["KolonGibi"]) and abs(noran - 0.10) > 0.002:
            bul("KOLON_GIBI_SINIF", r, f"N/(Ac fck) = {noran:.3f}, kolon gibi = {r['KolonGibi']}")
        if r["KolonGibi"]:
            s = sayi(r["sSar"]) or 0
            gc = sayi(r["gc"]) or 0
            lim = min(min(bw, h) / 3, 150, 6 * min(mc, ac, gc if gc else 99))
            if s > lim + 0.5:
                bul("KOLON_S", r, f"s={s:.0f} > {lim:.0f}")
            y = sorted(r["yanY"] or [])
            if len(y) >= 2 and min(b - a for a, b in zip(y, y[1:])) < 129.5:
                bul("YAN_ARALIK", r, f"yan siralar {[round(v) for v in y]}")
            if y and gc + 1e-6 < min(mc, ac):
                bul("YAN_CAP", r, f"yan O{gc:.0f} < egilme O{min(mc, ac):.0f}")
            # bagimsiz P-M3
            cub = kesit(r, bw, h, smin)
            fz = kuvvet.get(r["UniqueName"], [])
            L = max((st for st, *_ in fz), default=0)
            enb, pm_ayr = 0.0, ""
            for bolge, f in (("I", lambda x: x <= 0.25 * L), ("orta", lambda x: 0.25 * L < x < 0.75 * L), ("J", lambda x: x >= 0.75 * L)):
                cb = cub[bolge]
                for st, P, _, M in fz:
                    if not f(st):
                        continue
                    mr = pm_kapasite(bw, h, cb, -P, M >= 0)
                    o = abs(M) / mr if mr > 1e-6 else (0 if abs(M) < 1e-3 else 99)
                    if o > enb:
                        enb, pm_ayr = o, f"{bolge} N={-P:.0f} M={M:.0f} Mr={mr:.0f}"
            pm = sayi(r["pm"])
            if enb > 1.05:
                bul("PM_YETERSIZ", r, f"bagimsiz oran {enb:.2f} ({pm_ayr}), program {pm}")
            if pm is not None and abs(pm - enb) > 0.10 * max(enb, 0.3):
                bul("PM_FARK", r, f"program {pm:.2f}, bagimsiz {enb:.2f} ({pm_ayr})")


    # 7) acilim cubuklari - dizi bazinda
    satir = {(r["Story"], r["Beam"]): r for r in d["kiris"]}
    for dz in d.get("dizi", []):
        acs = dz["Aciklik"]
        cub = dz["Cubuk"]
        for i, a in enumerate(acs):
            r = satir.get((dz["Story"], a["Beam"]))
            if r is None or sayi(r["ma"]) is None:
                continue
            orta = (a["X0"] + a["X1"]) / 2
            for rol, n, c in (("montaj", r["ma"], r["mc"]), ("alt", r["aa"], r["ac"])):
                var = sum(alan(b["Adet"], b["Cap"]) for b in cub if b["Rol"] == rol and b["XBas"] <= orta <= b["XSon"])
                if var + TOL < alan(n, c):
                    bul("CUBUK_EKSIK", r, f"{rol}: acilimda aciklik ortasinda {var:.2f} cm2 < secilen {alan(n, c):.2f} ({n:.0f}O{c:.0f})")
            # konsol serbest ucu: hicbir cubuk betonun ucundan disari tasmamali
            if r["Konsol"] in ("I", "J"):
                serbest_sol = (r["Konsol"] == "I") != a["Ters"]
                for b in cub:
                    if serbest_sol and b["XBas"] < a["X0"] - 0.005 and b["XSon"] > a["X0"]:
                        bul("KONSOL_TASMA", r, f'{b["Rol"]} {b["Adet"]}O{b["Cap"]} ucu {a["X0"] - b["XBas"]:.2f} m disarida')
                        break
                    if not serbest_sol and b["XSon"] > a["X1"] + 0.005 and b["XBas"] < a["X1"]:
                        bul("KONSOL_TASMA", r, f'{b["Rol"]} {b["Adet"]}O{b["Cap"]} ucu {b["XSon"] - a["X1"]:.2f} m disarida')
                        break
            # ilave: I ucu = mesnet i+1, J ucu = mesnet i+2 (dizi yonunde); ters kiriste I/J yer degistirir
            uclar = (("I", r["iai"], r["ici"]), ("J", r["iaj"], r["icj"]))
            for uc, n, c in uclar:
                n, c = sayi(n) or 0, sayi(c) or 0
                if n <= 0:
                    continue
                sol_uc = (uc == "I") != a["Ters"]
                mesnet = f"mesnet {i + 1}" if sol_uc else f"mesnet {i + 2}"
                bar = [b for b in cub if b["Rol"] == "ilave" and b["AciklikAd"] == mesnet]
                var = sum(alan(b["Adet"], b["Cap"]) for b in bar)
                if var + TOL < alan(n, c):
                    bul("CUBUK_EKSIK", r, f"{uc} ilavesi {n:.0f}O{c:.0f}: acilimda {mesnet} {var:.2f} cm2")
                    continue
                yarim = (a["La"] - a["Ln"]) / 2
                if r["Konsol"] and a["Ln"] > 0:
                    # konsol: ilave serbest uca uzanmiyorsa kesildigi yerde montaj (1 - x/ln)^2 talebi tasimali
                    if sol_uc:
                        x = max(b["XSon"] for b in bar) - (a["X0"] + yarim)
                    else:
                        x = (a["X1"] - yarim) - min(b["XBas"] for b in bar)
                    kalan = max(0.0, 1 - x / a["Ln"]) ** 2
                    if x < a["Ln"] - 0.1 and alan(r["ma"], r["mc"]) + TOL < kalan * (alan(r["ma"], r["mc"]) + alan(n, c)):
                        bul("KONSOL_ILAVE", r, f"ilave {x:.2f} m'de bitiyor (ln {a['Ln']:.2f}); montaj {alan(r['ma'], r['mc']):.2f} < %{100 * kalan:.0f} x mesnet")
                if r["Konsol"] == "" and a["Ln"] > 0:
                    if sol_uc:
                        uzanma = max(b["XSon"] for b in bar) - (a["X0"] + yarim)
                    else:
                        uzanma = (a["X1"] - yarim) - min(b["XBas"] for b in bar)
                    if uzanma < 0.25 * a["Ln"] - 0.02:
                        bul("ILAVE_BOY", r, f"{uc} ilavesi mesnet yuzunden {uzanma:.2f} m < ln/4 = {a['Ln'] / 4:.2f} m")

    return {"kiris": len(d["kiris"]), "bulgu": bulgu, "cikti_hata": d.get("cikti_hata", [])}


def kesit(r, bw, h, smin):
    """Bolge bolge (I/orta/J) kesitteki cubuklar [(y ustten, As mm2)] - bagimsiz yerlesim."""
    ma, mc, aa, ac = r["ma"], r["mc"], r["aa"], r["ac"]
    y1 = PAS + ETR + mc / 2
    m1 = min(ma, bir_sirada(bw, mc, smin))
    ust = [(y1, m1 * math.pi * mc * mc / 4)]
    y2 = y1
    if ma > m1:
        y2 = y1 + mc + 25
        ust.append((y2, (ma - m1) * math.pi * mc * mc / 4))
    ya = h - PAS - ETR - ac / 2
    a1 = min(aa, bir_sirada(bw, ac, smin))
    alt = [(ya, a1 * math.pi * ac * ac / 4)]
    if aa > a1:
        alt.append((ya - ac - 25, (aa - a1) * math.pi * ac * ac / 4))
    gc = sayi(r["gc"]) or 0
    yan = [(y, 2 * math.pi * gc * gc / 4) for y in r["yanY"] or []]
    sonuc = {}
    for bolge, (n, c) in (("I", (r["iai"], r["ici"])), ("J", (r["iaj"], r["icj"])), ("orta", (0, 0))):
        n, c = sayi(n) or 0, sayi(c) or 0
        il = []
        if n > 0:
            tek = (sayi(r["msira"]) or 1) <= 1 and ma == m1
            il = [(y1 if tek else y2 + (mc + c) / 2 + 25, n * math.pi * c * c / 4)]
        sonuc[bolge] = ust + il + alt + yan
    return sonuc


if __name__ == "__main__":
    ayar = json.loads(sys.argv[3]) if len(sys.argv) > 3 else {}
    s = denetle(sys.argv[1], sys.argv[2], ayar)
    if "cokme" in s:
        print("COKME", s["cokme"]); sys.exit()
    say = Counter((k, ss) for k, _, ss, _ in s["bulgu"])
    print(f'{s["kiris"]} kiris; cikti hatasi: {s["cikti_hata"]}')
    for kod in KONTROLLER:
        a, b = say[(kod, True)], say[(kod, False)]
        if a or b:
            ornek = [f"{k}: {m}" for kk, k, ss, m in s["bulgu"] if kk == kod][:3]
            print(f"  {kod:18s} sessiz {a:4d}  bayrakli {b:4d}   {ornek}")
