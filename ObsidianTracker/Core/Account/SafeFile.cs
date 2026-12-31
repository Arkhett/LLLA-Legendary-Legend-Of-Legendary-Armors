// Writing of the save files.
using System;
using System.IO;

namespace LLLA.Core
{
    /// <summary>File writes that survive a crash.</summary>
    public static class SafeFile
    {
        /// <summary>
        /// Writes a temp file and swaps it in, so a crash mid-write never leaves a half file. With <paramref name="backup"/> the
        /// replaced file is kept there; a backup that cannot be written does not stop the save.
        /// </summary>
        public static void WriteAtomic(string path, string text, string backup = null)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (backup != null && File.Exists(path))
            {
                try { File.Replace(tmp, path, backup); return; }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
