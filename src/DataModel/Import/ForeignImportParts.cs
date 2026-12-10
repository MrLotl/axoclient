namespace AxoClient.DataModel.Import
{
    public sealed record ForeignImportParts(bool Worlds = true, bool Mods = true, bool Packs = true, bool Settings = true, bool Screenshots = true);
}
