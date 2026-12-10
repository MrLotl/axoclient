using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Game.Contract;
using AxoClient.Settings.Contract;

namespace AxoClient.Launch.Checks
{
    public sealed class JavaCheck : LaunchCheck
    {
        private readonly IJavaManager _java;
        private readonly ISettingsManager _settings;

        public JavaCheck(IJavaManager java, ISettingsManager settings)
        {
            _java = java;
            _settings = settings;
        }

        public override string Id => "java";
        public override LaunchPhase Phase => LaunchPhase.GameFiles;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            var custom = context.Settings.Defaults.Java;
            if (custom == "auto")
            {
                context.JavaOverride = null;
                return [await Ok()];
            }
            context.JavaOverride = custom;
            var required = await _java.RequiredMajor(context.VersionName ?? context.Instance.Minecraft.Version);
            var major = File.Exists(custom) ? await _java.ReadMajor(custom, cancellationToken) : null;
            if (major is { } majorVersion && await _java.IsCompatible(majorVersion, required))
            {
                return [await Ok()];
            }

            return [new CheckResult(Id, Severity.Warning,
                major == null
                    ? new TextRef("pipeline.java.notFound", ("path", Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(custom))) ?? custom))
                    : new TextRef("pipeline.java.mismatch", ("have", major), ("need", required)),
                [
                    new CheckAction("auto", new TextRef("pipeline.action.javaAuto"), async (launchContext, _) =>
                    {
                        launchContext.JavaOverride = null;
                        await _settings.Update(settings => { settings.Defaults.Java = "auto"; return Task.CompletedTask; });
                    }, true)
                ], Key: $"java-mismatch:{required}")];
        }
    }
}
