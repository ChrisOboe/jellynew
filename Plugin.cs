// Registers Jellynew with the Jellyfin plugin manager.
// https://jellyfin.org/docs/general/server/plugins/

using MediaBrowser.Common.Plugins;

namespace Jellyfin.Plugin.Jellynew;

public sealed class Plugin : BasePlugin
{
    public Plugin()
    {
        var assembly = typeof(Plugin).Assembly;
        SetAttributes(assembly.Location, Path.GetDirectoryName(assembly.Location)!, assembly.GetName().Version!);
        SetId(new Guid("2d8fb7c3-392e-48ee-80b9-2fd315550fa2"));
    }

    public override string Name => "Jellynew";

    public override string Description => "Preserves Date Added when media files are replaced.";
}
