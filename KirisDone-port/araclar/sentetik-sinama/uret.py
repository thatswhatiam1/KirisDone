"""
SENTETIK ETABS MODELI URETICI (KirisDone sinamasi icin).

Gercek bir modele gerek kalmadan, ETABS'in disa aktardigi tablolarin AYNI bicimiyle
(.xlsx, her tablo ayri sayfa, 1. satir "TABLE:  ...", 2. satir baslik, 3. satir birim)
cok farkli kesit / aciklik / talep / eksenel kuvvet senaryolari uretir.

Kullanim:  python uret.py <senaryo> <tohum> <cikti.xlsx>
Senaryolar: SENARYOLAR sozlugune bakin.
"""
import math
import random
import sys

import openpyxl

FCK, FYK = 30.0, 420.0
FCD, FYD = FCK / 1.5, FYK / 1.15
FCTD = 0.35 * math.sqrt(FCK) / 1.5
RHO_MIN = 0.8 * FCTD / FYD              # TS500 asgari cekme donatisi orani


# ----------------------------------------------------------------------------- senaryolar
# Her senaryo: kat sayisi, aciklik araligi (m), kesit havuzu (bw, h cm), talep olcegi,
# ozel ogeler (konsol, tali, perde, eksenel).
SENARYOLAR = {
    "konut":    dict(kat=3, nx=4, ny=3, acik=(3.0, 6.0), kesit=[(25, 50), (30, 50), (30, 60)], talep=(0.4, 1.0)),
    "ofis":     dict(kat=3, nx=4, ny=3, acik=(6.0, 9.0), kesit=[(40, 70), (50, 70), (50, 80), (60, 90)], talep=(0.6, 1.3)),
    "yassi":    dict(kat=2, nx=4, ny=3, acik=(4.0, 6.5), kesit=[(60, 32), (80, 35), (100, 30), (120, 32)], talep=(0.5, 1.2)),
    "derin":    dict(kat=2, nx=3, ny=2, acik=(6.0, 10.0), kesit=[(60, 120), (80, 150), (50, 100)], talep=(0.6, 1.4), perde=True),
    "eksenel":  dict(kat=3, nx=3, ny=3, acik=(4.0, 7.0), kesit=[(40, 60), (50, 50), (60, 60), (80, 80)], talep=(0.4, 1.1), eksenel=True),
    "dar":      dict(kat=2, nx=4, ny=3, acik=(4.0, 7.0), kesit=[(25, 60), (25, 70), (30, 70)], talep=(1.0, 1.8)),
    "konsol":   dict(kat=2, nx=4, ny=3, acik=(3.5, 6.5), kesit=[(30, 60), (40, 60), (30, 50)], talep=(0.5, 1.2), konsol=True, tali=True),
    "perdeli":  dict(kat=3, nx=4, ny=3, acik=(3.0, 7.0), kesit=[(30, 60), (40, 70), (30, 80)], talep=(0.5, 1.3), perde=True, tali=True),
    "karisik":  dict(kat=3, nx=5, ny=4, acik=(1.5, 9.5), kesit=[(25, 50), (35, 55), (45, 65), (70, 90), (50, 50), (90, 40), (30, 120)],
                     talep=(0.2, 1.7), konsol=True, tali=True, perde=True, eksenel=True),
}

# Buyuk proje (hiz ve saglamlik): matrise girmez, ayri kosulur.
BUYUK = {
    "buyuk": dict(kat=12, nx=8, ny=6, acik=(3.0, 8.0), kesit=[(30, 60), (40, 60), (40, 70), (50, 70), (25, 50), (60, 90)],
                  talep=(0.3, 1.5), konsol=True, tali=True, perde=True, eksenel=True),
}


class Model:
    """Tablolari satir satir biriktirir, sonunda xlsx'e yazar."""

    def __init__(self, rnd):
        self.rnd = rnd
        self.nokta = []        # (ad, kat, x, y, z)
        self.kesit_atama = []  # (kat, label, uniq, sekil, kesit adi)
        self.kiris = []        # (uniq, kat, label, ptI, ptJ, L)
        self.kolon = []        # (kat, label, uniq, ptI, ptJ)
        self.perde = []        # (kat, label, uniq, p1..p4)
        self.zarf = []         # (kat, label, uniq, kesit, yer, Mneg, AsTop, Mpos, AsBot)
        self.kuvvet = []       # (kat, label, uniq, komb, istasyon, P, V2, M3)
        self.offset = []       # (kat, label, uniq, offI, offJ)
        self.sayac = 1000
        self.nokta_ad = {}

    def yeni_ad(self):
        self.sayac += 1
        return str(self.sayac)

    def nokta_al(self, kat, x, y, z):
        anahtar = (kat, round(x, 4), round(y, 4))
        if anahtar not in self.nokta_ad:
            ad = self.yeni_ad()
            self.nokta_ad[anahtar] = ad
            self.nokta.append((ad, kat, x, y, z))
        return self.nokta_ad[anahtar]


# ----------------------------------------------------------------------------- talep
def donati_alani(M_kNm, bw_cm, h_cm):
    """Basit TS500 egilme donatisi (mm2): As = M / (fyd * 0.9 d), asgari oranla."""
    d = h_cm * 10 - 50
    if M_kNm <= 0.01:
        return 0.0
    As = M_kNm * 1e6 / (FYD * 0.9 * d)
    return max(As, RHO_MIN * bw_cm * 10 * d)


def kiris_ekle(m, kat, z, label, pI, pJ, L, bw, h, olcek, uc_tip, eksenel_oran=0.0, cekme=False,
               off=(0.25, 0.25)):
    """Bir kirisin zarf satirlarini ve kuvvet istasyonlarini uretir.

    uc_tip: ("kolon"|"serbest"|"kiris", ...) iki uc icin - konsolda serbest uc momentsizdir.
    """
    rnd = m.rnd
    uniq = m.yeni_ad()
    kesit = f"B{bw}*{h}"
    m.kiris.append((uniq, kat, label, pI, pJ, L))
    m.kesit_atama.append((kat, label, uniq, "Concrete Rectangular", kesit))
    m.offset.append((kat, label, uniq, off[0], off[1]))

    ln = max(L - off[0] - off[1], 0.3)
    w = rnd.uniform(15, 70) * olcek * (bw * h / 1500.0) ** 0.5        # kN/m
    konsol = "serbest" in uc_tip
    if konsol:
        Mneg_g = w * ln * ln / 2
        ME = 0.0
    else:
        Mneg_g = w * ln * ln / 12
        ME = rnd.uniform(0.3, 1.6) * Mneg_g * olcek + rnd.uniform(0, 40) * olcek * h / 60

    # uclar: negatif (ust) ve pozitif (alt) talep; I ve J biraz farkli
    def uc(serbest):
        if serbest:
            return 0.0, 0.0
        f = rnd.uniform(0.75, 1.25)
        neg = (Mneg_g + ME) * f
        pos = max(ME * f - 0.5 * Mneg_g, 0.0)
        return neg, pos

    serbestI, serbestJ = uc_tip[0] == "serbest", uc_tip[1] == "serbest"
    negI, posI = uc(serbestI)
    negJ, posJ = uc(serbestJ)
    if konsol:   # mesnet tarafinda tam moment
        if serbestJ:
            negI, posI = Mneg_g * 1.1, 0.0
        else:
            negJ, posJ = Mneg_g * 1.1, 0.0
    pos_orta = 0.0 if konsol else w * ln * ln / 24 * rnd.uniform(0.9, 1.5)
    neg_orta = 0.15 * max(negI, negJ) * rnd.random()

    # bazen asiri talep: dar kesite sigmayacak kadar
    if rnd.random() < 0.05:
        k = rnd.uniform(1.5, 2.5)
        negI, negJ = negI * k, negJ * k

    for yer, mn, mp in (("End-I", negI, posI), ("Middle", neg_orta, pos_orta), ("End-J", negJ, posJ)):
        AsT = donati_alani(mn, bw, h)
        AsB = donati_alani(mp, bw, h)
        # ETABS orta bolgede de asgariyi verir
        if yer == "Middle" and AsT == 0:
            AsT = donati_alani(0.02, bw, h) * 0.5
        m.zarf.append((kat, label, uniq, kesit, yer, -mn, round(AsT), mp, round(AsB)))

    # kuvvetler: UDConS1 dusey, UDConS2 / UDConS3 deprem (+/-)
    Ac = bw * h * 100.0                    # mm2
    Pd = eksenel_oran * Ac * FCK / 1000.0  # kN
    for komb, me_isaret, p_isaret in (("UDConS1", 0, 0.3), ("UDConS2", 1, 1.0), ("UDConS3", -1, -0.6)):
        P = -Pd * p_isaret                       # ETABS: basinc negatif
        if cekme:
            P = -P
        if komb == "UDConS1" and eksenel_oran == 0:
            P = rnd.uniform(-5, 5)
        for i in range(6):
            x = ln * i / 5
            if konsol:
                serbest_uzaklik = ln - x if serbestJ else x      # serbest uca uzaklik
                M3 = -w * serbest_uzaklik ** 2 / 2
                V2 = w * serbest_uzaklik
            else:
                Mg = -Mneg_g + w * x * (ln - x) / 2
                Me = me_isaret * ME * (1 - 2 * x / ln)
                M3 = Mg + Me
                V2 = w * (ln / 2 - x) - me_isaret * 2 * ME / ln
            m.kuvvet.append((kat, label, uniq, komb, round(x + off[0], 4), round(P, 2), round(V2, 2), round(M3, 2)))
    return uniq


# ----------------------------------------------------------------------------- bina
def bina_uret(senaryo, tohum):
    s = SENARYOLAR.get(senaryo) or BUYUK[senaryo]
    rnd = random.Random(tohum)
    m = Model(rnd)

    xs = [0.0]
    for _ in range(s["nx"]):
        xs.append(xs[-1] + round(rnd.uniform(*s["acik"]), 2))
    ys = [0.0]
    for _ in range(s["ny"]):
        ys.append(ys[-1] + round(rnd.uniform(*s["acik"]), 2))

    # perde: bir x aksinda (ilk iki aks arasi) - aradaki kiris perdeye saplanir
    perde_aks = None
    if s.get("perde"):
        perde_aks = rnd.randrange(0, s["ny"] + 1)       # y = ys[perde_aks] uzerinde, x0-x1 arasi perde

    katlar = [f"Story{i + 1}" for i in range(s["kat"])]
    lab = 0
    kolon_lab = 0
    z0 = 0.0
    alt_noktalar = {}
    for ki, kat in enumerate(katlar):
        z = 3.2 * (ki + 1)
        # bazi kesitler katta sabit, bazilari kirise gore
        for (x, y) in [(x, y) for x in xs for y in ys]:
            alt = alt_noktalar.get((x, y))
            ust = m.nokta_al(kat, x, y, z)
            if alt is None:
                alt = m.nokta_al("Base", x, y, 0.0)
            kolon_lab += 1
            kb = rnd.choice([40, 50, 60, 70])
            kh = rnd.choice([40, 50, 60, 70, 80])
            m.kolon.append((kat, f"C{kolon_lab}", m.yeni_ad(), alt, ust))
            m.kesit_atama.append((kat, f"C{kolon_lab}", m.kolon[-1][2], "Concrete Rectangular", f"C{kb}*{kh}"))
            alt_noktalar[(x, y)] = ust

        if perde_aks is not None:
            y = ys[perde_aks]
            a, b = xs[0], xs[1]
            p1 = m.nokta_al(kat, a, y, z); p2 = m.nokta_al(kat, b, y, z)
            q1 = m.nokta_al("Base" if ki == 0 else katlar[ki - 1], a, y, z - 3.2)
            q2 = m.nokta_al("Base" if ki == 0 else katlar[ki - 1], b, y, z - 3.2)
            m.perde.append((kat, f"W1", m.yeni_ad(), p1, p2, q2, q1))
            m.kesit_atama.append((kat, "W1", m.perde[-1][2], "Wall", "P30"))

        def kesit_sec():
            return rnd.choice(s["kesit"])

        olcek_kat = 1.0 + 0.15 * (len(katlar) - ki - 1)          # alt katlarda deprem momenti buyuk

        # aks kirisleri: x yonu ve y yonu, her aks boyunca SUREKLI dizi (ayni kesit cogunlukla)
        for yi, y in enumerate(ys):
            bw, h = kesit_sec()
            for i in range(len(xs) - 1):
                if perde_aks == yi and i == 0:
                    continue     # perde var - kiris yok (perde bu aciklikta)
                if rnd.random() < 0.15:
                    bw, h = kesit_sec()                             # dizide kesit degisimi
                lab += 1
                L = xs[i + 1] - xs[i]
                eks, cek = _eksenel(s, rnd)
                kiris_ekle(m, kat, z, f"B{lab}", m.nokta_al(kat, xs[i], y, z), m.nokta_al(kat, xs[i + 1], y, z),
                           L, bw, h, rnd.uniform(*s["talep"]) * olcek_kat, ("kolon", "kolon"), eks, cek)
        for xi, x in enumerate(xs):
            bw, h = kesit_sec()
            for j in range(len(ys) - 1):
                if rnd.random() < 0.15:
                    bw, h = kesit_sec()
                lab += 1
                L = ys[j + 1] - ys[j]
                eks, cek = _eksenel(s, rnd)
                kiris_ekle(m, kat, z, f"B{lab}", m.nokta_al(kat, x, ys[j], z), m.nokta_al(kat, x, ys[j + 1], z),
                           L, bw, h, rnd.uniform(*s["talep"]) * olcek_kat, ("kolon", "kolon"), eks, cek)

        # tali kirisler: x aciklik ortasinda, iki y-aks kirisine oturur (kolonsuz uclar)
        if s.get("tali"):
            for i in range(len(xs) - 1):
                if rnd.random() < 0.5:
                    continue
                xm = round((xs[i] + xs[i + 1]) / 2, 3)
                bw, h = rnd.choice([(25, 50), (30, 50), (30, 60)])
                for j in range(len(ys) - 1):
                    lab += 1
                    L = ys[j + 1] - ys[j]
                    kiris_ekle(m, kat, z, f"B{lab}", m.nokta_al(kat, xm, ys[j], z), m.nokta_al(kat, xm, ys[j + 1], z),
                               L, bw, h, rnd.uniform(0.3, 0.8), ("kiris", "kiris"), off=(0.15, 0.15))

        # konsollar: cevre kolonlarindan disari
        if s.get("konsol"):
            for xi, x in enumerate(xs):
                if rnd.random() < 0.4:
                    continue
                Lk = round(rnd.uniform(1.2, 2.8), 2)
                bw, h = rnd.choice([(30, 60), (30, 50), (40, 70)])
                lab += 1
                kiris_ekle(m, kat, z, f"B{lab}", m.nokta_al(kat, x, ys[-1], z), m.nokta_al(kat, x, ys[-1] + Lk, z),
                           Lk, bw, h, rnd.uniform(0.6, 1.4), ("kolon", "serbest"), off=(0.25, 0.0))
    return m


def _eksenel(s, rnd):
    """Eksenel senaryoda kirislerin bir kismina 0.03-0.40 Ac fck eksenel kuvvet."""
    if not s.get("eksenel") or rnd.random() < 0.45:
        return 0.0, False
    return rnd.uniform(0.03, 0.40), rnd.random() < 0.25


# ----------------------------------------------------------------------------- yazim
def sayfa(wb, ad, baslik, sutunlar, birimler, satirlar):
    ws = wb.create_sheet(ad[:31])
    ws.append([f"TABLE:  {baslik}"])
    ws.append(sutunlar)
    ws.append(birimler)
    for r in satirlar:
        ws.append(list(r))


def yaz(m, yol):
    wb = openpyxl.Workbook(write_only=True)
    sayfa(wb, "Program Control", "Program Control",
          ["ProgramName", "Version", "ProgLevel", "LicenseNum", "CurrUnits", "StlFrmCode", "CompBmCode",
           "CompColCode", "StlJstCode", "ConcFrmCode", "ConcSlbCode", "ShrWallCode"],
          [""] * 12, [("ETABS", "23.2.0", "Ultimate", None, "kN, m, C", "", "", "", "", "TS 500-2000(R2018)", "", "")])
    sayfa(wb, "Point Object Connectivity", "Point Object Connectivity",
          ["UniqueName", "Is Auto Point", "Story", "PointBay", "IsSpecial", "X", "Y", "Z", "GUID"],
          ["", "", "", "", "", "m", "m", "m", ""],
          [(a, "No", k, a, "No", x, y, z, "") for a, k, x, y, z in m.nokta])
    sayfa(wb, "Frame Assigns - Sect Prop", "Frame Assignments - Section Properties",
          ["Story", "Label", "UniqueName", "Shape", "Auto Select List", "Section Property"],
          [""] * 6, [(k, l, u, sh, "N.A.", ad) for k, l, u, sh, ad in m.kesit_atama if sh != "Wall"])
    sayfa(wb, "Frame Assigns - Offsets", "Frame Assignments - End Length Offsets",
          ["Story", "Label", "UniqueName", "Offset Option", "Offset I", "Offset J", "Rigid Factor"],
          ["", "", "", "", "m", "m", ""],
          [(k, l, u, "User", oi, oj, 0) for k, l, u, oi, oj in m.offset])
    sayfa(wb, "Element Forces - Beams", "Element Forces - Beams",
          ["Story", "Beam", "Unique Name", "Output Case", "Case Type", "Step Type", "Station", "P", "V2", "V3",
           "T", "M2", "M3", "Element", "Elem Station", "Location"],
          ["", "", "", "", "", "", "m", "kN", "kN", "kN", "kN-m", "kN-m", "kN-m", "", "m", ""],
          [(k, l, u, c, "Combination", None, st, P, V, 0, 0, 0, M, f"{u}-1", st, None)
           for k, l, u, c, st, P, V, M in m.kuvvet])
    sayfa(wb, "Conc Bm Flx Env - TS 500-R2018", "Concrete Beam Flexure Envelope - TS 500-2000(R2018)",
          ["Story", "Label", "UniqueName", "Section", "Location", "-ve Moment Combo", "-ve Moment", "As Top",
           "+ve Moment Combo", "+ve Moment", "As Bot", "Status"],
          ["", "", "", "", "", "", "kN-m", "mm²", "", "kN-m", "mm²", ""],
          [(k, l, u, se, yer, "UDConS2", round(mn, 2), At, "UDConS2", round(mp, 2), Ab, None)
           for k, l, u, se, yer, mn, At, mp, Ab in m.zarf])
    sayfa(wb, "Beam Object Connectivity", "Beam Object Connectivity",
          ["Unique Name", "Story", "BeamBay", "UniquePtI", "UniquePtJ", "Length", "GUID"],
          ["", "", "", "", "", "m", ""], [(u, k, l, pi, pj, round(L, 4), "") for u, k, l, pi, pj, L in m.kiris])
    sayfa(wb, "Column Object Connectivity", "Column Object Connectivity",
          ["UniqueName", "Story", "ColumnBay", "UniquePtI", "UniquePtJ", "Length", "GUID"],
          ["", "", "", "", "", "m", ""], [(u, k, l, pi, pj, 3.2, "") for k, l, u, pi, pj in m.kolon])
    if m.perde:
        sayfa(wb, "Wall Object Connectivity", "Wall Object Connectivity",
              ["UniqueName", "Story", "WallBay", "UniquePt1", "UniquePt2", "UniquePt3", "UniquePt4", "Area", "GUID"],
              ["", "", "", "", "", "", "", "m²", ""],
              [(u, k, l, a, b, c, d, 0, "") for k, l, u, a, b, c, d in m.perde])
        sayfa(wb, "Area Assigns - Sect Prop", "Area Assignments - Section Properties",
              ["Story", "Label", "UniqueName", "Section Property"], [""] * 4,
              [(k, l, u, ad) for k, l, u, sh, ad in m.kesit_atama if sh == "Wall"])
    wb.save(yol)


if __name__ == "__main__":
    senaryo, tohum, yol = sys.argv[1], int(sys.argv[2]), sys.argv[3]
    m = bina_uret(senaryo, tohum)
    yaz(m, yol)
    print(f"{senaryo}/{tohum}: {len(m.kiris)} kiris, {len(m.kolon)} kolon, {len(m.perde)} perde -> {yol}")
