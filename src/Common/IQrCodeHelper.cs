namespace AxoClient.Common
{
    /// <summary>QR-Codes ohne fremde Bibliothek, z. B. für die Einrichtung der Zwei-Faktor-Bestätigung.</summary>
    public interface IQrCodeHelper
    {
        /// <summary>Module des QR-Codes (true = dunkel), ohne Ruhezone. Byte-Modus, Fehlerkorrektur M, Version 1 bis 10.</summary>
        bool[,] Encode(string text);

        /// <summary>Der QR-Code als SVG (schwarz auf weiß, mit Ruhezone), passend zum Einbetten in die Oberfläche.</summary>
        string Svg(string text);
    }
}
