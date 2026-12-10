namespace AxoClient.Common
{
    public interface IQrCodeHelper
    {
        bool[,] Encode(string text);

        string Svg(string text);
    }
}
