namespace KirisDone.Core.Model;

/// <summary>
/// Deprem Tasarim Sinifi - TBDY 7.4.2.3'un ayirdigi iki grup.
///
/// Madde: "DTS 1, 1a ve DTS 2, 2a olan tasiyici sistemlerde, kiris
/// mesnedindeki alt donati, ayni mesnetteki ust donatinin %50'sinden daha
/// az olamaz. Ancak, diger durumlarda bu oran %30'a indirilebilir."
///
/// Program bugune kadar hep %50 uyguluyordu; secim 2026-09-12'de acildi ve
/// varsayilan degismedi.
/// </summary>
public enum DepremTasarimSinifi
{
    /// <summary>DTS 1, 1a, 2, 2a - oran %50.</summary>
    BirVeyaIki,

    /// <summary>DTS 3, 3a, 4, 4a - oran %30'a indirilebilir.</summary>
    UcVeyaDort,
}
