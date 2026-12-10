namespace AxoClient.Common
{
    public interface IQrCodeHelper
    {
        Task<bool[,]> Encode(string text);

        Task<string> Svg(string text);
    }
}
