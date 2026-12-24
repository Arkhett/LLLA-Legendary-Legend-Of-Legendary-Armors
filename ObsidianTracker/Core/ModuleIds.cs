// Fixed names of the module: Blish HUD namespace, save folder and embedded data prefix.
namespace LLLA.Core
{
    /// <summary>
    /// The module's fixed names: its Blish HUD namespace (as in manifest.json), its save folder and the prefix of its embedded data files.
    /// </summary>
    public static class ModuleIds
    {
        /// <summary>The manifest's "namespace"; window ids start with it so Blish HUD keeps their positions apart from other modules'.</summary>
        public const string Namespace = "arkhett.obsidiantracker";

        /// <summary>The module's GitHub page (the manifest's "url").</summary>
        public const string RepoUrl = "https://github.com/Arkhett/LLLA-Legendary-Legend-of-Legendary-Armors";

        /// <summary>The save folder under Blish HUD's settings (the manifest's "directories").</summary>
        public const string SaveFolder = "llla";

        /// <summary>Resource name prefix of the embedded Data/ folder: Data/&lt;set&gt;/&lt;file&gt; is DataResource + set + "." + file.</summary>
        public const string DataResource = "LLLA.Data.";

        /// <summary>The id of one of the module's windows.</summary>
        public static string Window(string name) => Namespace + "." + name;
    }
}
