namespace AxoClient.Skins.Contract
{
    public interface ISkinFiles
    {
        bool IsValidSkin(byte[] png);

        bool IsValidCape(byte[] png);

        string IdOf(byte[] png);
    }
}
