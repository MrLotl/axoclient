namespace AxoClient.Skins.Contract
{
    public interface ISkinFiles
    {
        Task<bool> IsValidSkin(byte[] png);

        Task<bool> IsValidCape(byte[] png);

        Task<string> IdOf(byte[] png);
    }
}
