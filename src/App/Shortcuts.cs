using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Glint
{
    sealed class Shortcuts
    {
        readonly IntPtr handle;
        readonly Action<string> run;
        readonly List<string> actions = new List<string>();
        public readonly HashSet<string> Failed = new HashSet<string>();

        public Shortcuts(IntPtr handle, Action<string> run)
        {
            this.handle = handle;
            this.run = run;
        }

        public void Press(int id)
        {
            if (id >= 0 && id < actions.Count) run(actions[id]);
        }

        public void Suspend()
        {
            for (int i = 0; i < actions.Count; i++) Native.UnregisterHotKey(handle, i);
            actions.Clear();
            KeyHook.Bindings.Clear();
        }

        public void Register()
        {
            Suspend();
            Failed.Clear();
            foreach (var pair in Settings.Current.Hotkeys) Bind(pair.Key, pair.Value);
            foreach (var d in Settings.Current.Destinations)
                if (!string.IsNullOrEmpty(d.Hotkey)) Bind("upload:" + d.Id, d.Hotkey);
        }

        void Bind(string action, string shortcut)
        {
            if (!Settings.ParseHotkey(shortcut, out var mod, out var vk)) return;
            if (vk == (uint)Keys.PrintScreen && Settings.ParseKeys(shortcut, out var combo))
            {
                KeyHook.Bindings[combo] = () => run(action);
                return;
            }
            if (Native.RegisterHotKey(handle, actions.Count, mod | 0x4000, vk)) actions.Add(action);
            else Failed.Add(action);
        }

        public string FailureText
        {
            get
            {
                if (Failed.Count == 0) return "";
                var labels = new List<string>();
                foreach (var key in Settings.Current.Hotkeys.Keys)
                    if (Failed.Contains(key)) labels.Add(Settings.Labels.TryGetValue(key, out var label) ? L.T(label) : key);
                foreach (var d in Settings.Current.Destinations)
                    if (Failed.Contains("upload:" + d.Id)) labels.Add(L.T("Upload") + " " + d.Name);
                return string.Join(", ", labels);
            }
        }
    }
}
