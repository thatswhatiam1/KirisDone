"""
BOZUK GIRDI SINAMASI: gecerli bir sentetik modeli bilerek bozar (eksik tablo, bos hucre,
virgullu sayi, cozulemeyen kesit adi, sifir boylu kiris ...). Program COKMEMELI: ya anlasilir
bir hata mesajiyla durmali ya da sorunu bayrakla soyleyip devam etmeli.

Kullanim: python bozuk.py <gecerli.xlsx> <cikti-klasoru>
"""
import os
import random
import sys

import openpyxl


def oku(yol):
    wb = openpyxl.load_workbook(yol)
    return wb


def sayfa(wb, bas):
    return next(ws for ws in wb.worksheets if ws.title.startswith(bas))


def satirlar(ws):
    return list(ws.iter_rows(min_row=4))


BOZMALAR = {}


def bozma(f):
    BOZMALAR[f.__name__] = f
    return f


@bozma
def kuvvet_tablosu_yok(wb, rnd):
    wb.remove(sayfa(wb, "Element Forces"))


@bozma
def kolon_tablosu_yok(wb, rnd):
    wb.remove(sayfa(wb, "Column Object"))


@bozma
def offset_tablosu_yok(wb, rnd):
    wb.remove(sayfa(wb, "Frame Assigns - Offsets"))


@bozma
def bos_hucreler(wb, rnd):
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.1:
            r[rnd.choice([7, 10])].value = None


@bozma
def yazi_hucreler(wb, rnd):
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.05:
            r[7].value = "N/A"
        if rnd.random() < 0.05:
            r[11].value = "O/S #2"


@bozma
def virgullu_sayi(wb, rnd):
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.2 and r[7].value is not None:
            r[7].value = str(r[7].value).replace(".", ",") + ",0"


@bozma
def cozulemeyen_kesit(wb, rnd):
    for r in satirlar(sayfa(wb, "Frame Assigns - Sect")):
        if str(r[4].value).startswith("B") and rnd.random() < 0.1:
            r[4].value = "KIRIS-OZEL"
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.05:
            r[3].value = "KIRIS-OZEL"


@bozma
def sifir_boy(wb, rnd):
    ws = sayfa(wb, "Beam Object")
    for r in satirlar(ws)[:5]:
        r[4].value = r[3].value      # J = I
        r[5].value = 0.0


@bozma
def baglantisi_olmayan(wb, rnd):
    ws = sayfa(wb, "Beam Object")
    rows = satirlar(ws)
    for r in rows[:4]:
        for c in r:
            c.value = None


@bozma
def cift_satir(wb, rnd):
    ws = sayfa(wb, "Conc Bm Flx")
    for r in satirlar(ws)[:30]:
        ws.append([c.value for c in r])


@bozma
def negatif_alan(wb, rnd):
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.05:
            r[7].value = -abs(r[7].value or 100)


@bozma
def orta_yok(wb, rnd):
    ws = sayfa(wb, "Conc Bm Flx")
    for r in satirlar(ws):
        if r[4].value == "Middle" and rnd.random() < 0.5:
            for c in r:
                c.value = None


@bozma
def birim_mm(wb, rnd):
    ws = sayfa(wb, "Point Object")
    for c in list(ws.iter_rows(min_row=3, max_row=3))[0][5:8]:
        c.value = "mm"
    for r in satirlar(ws):
        for c in r[5:8]:
            c.value = (c.value or 0) * 1000


@bozma
def baska_kombinasyon(wb, rnd):
    for r in satirlar(sayfa(wb, "Element Forces")):
        r[3].value = "COMB" + str(r[3].value)[-1]


@bozma
def bos_zarf(wb, rnd):
    ws = sayfa(wb, "Conc Bm Flx")
    ws.delete_rows(4, ws.max_row)


@bozma
def dev_talep(wb, rnd):
    for r in satirlar(sayfa(wb, "Conc Bm Flx")):
        if rnd.random() < 0.05:
            r[7].value = 1e6
            r[10].value = 1e6


@bozma
def kucuk_kesit(wb, rnd):
    for r in satirlar(sayfa(wb, "Frame Assigns - Sect")):
        if str(r[4].value).startswith("B") and rnd.random() < 0.1:
            r[4].value = "B15*20"


if __name__ == "__main__":
    kaynak, klasor = sys.argv[1], sys.argv[2]
    os.makedirs(klasor, exist_ok=True)
    for ad, f in BOZMALAR.items():
        wb = oku(kaynak)
        f(wb, random.Random(ad))
        wb.save(os.path.join(klasor, f"{ad}.xlsx"))
        print(ad)
