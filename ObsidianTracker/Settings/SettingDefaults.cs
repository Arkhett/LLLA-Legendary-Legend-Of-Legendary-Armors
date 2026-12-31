// Every setting's default, kept at its definition for "Reset all settings".
using System;
using System.Collections.Generic;
using Blish_HUD.Settings;

namespace LLLA
{
    /// <summary>
    /// Defines the module's settings and remembers what each is reset to. Every setting is defined through it, so none is left out of
    /// "Reset all settings"; progress data is no setting and stays.
    /// </summary>
    internal sealed class SettingDefaults
    {
        private readonly List<Action> _reset = new List<Action>();

        /// <summary>How many settings are defined.</summary>
        public int Count => _reset.Count;

        /// <summary>A setting reset to its default <paramref name="value"/>.</summary>
        public SettingEntry<T> Define<T>(SettingCollection settings, string key, T value, Func<string> name = null, Func<string> description = null) =>
            Keep(settings.DefineSetting(key, value, name, description), () => value);

        /// <summary>A setting whose default follows an older one, or is only a mark: a reset gives <paramref name="reset"/>.</summary>
        public SettingEntry<T> DefineAs<T>(SettingCollection settings, string key, T value, T reset, Func<string> name = null, Func<string> description = null) =>
            Keep(settings.DefineSetting(key, value, name, description), () => reset);

        /// <summary>A setting whose value is changed in place (a key binding): a reset gives a new one from <paramref name="make"/>.</summary>
        public SettingEntry<T> DefineNew<T>(SettingCollection settings, string key, Func<T> make, Func<string> name = null, Func<string> description = null) =>
            Keep(settings.DefineSetting(key, make(), name, description), make);

        private SettingEntry<T> Keep<T>(SettingEntry<T> entry, Func<T> value)
        {
            _reset.Add(() => entry.Value = value());
            return entry;
        }

        /// <summary>Gives every setting its default.</summary>
        public void Reset()
        {
            foreach (var reset in _reset) reset();
        }
    }
}
