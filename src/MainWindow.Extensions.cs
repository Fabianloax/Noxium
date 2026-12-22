using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Noxium;

// Extension library actions: install from the Chrome Web Store or a local package, toggle, remove,
// and open extension pages as regular tabs. Installs are scoped to the tab's space (profile).
public partial class MainWindow
{
    readonly HashSet<string> _extOps = new(StringComparer.OrdinalIgnoreCase);

    void SendExtResult(Tab tab, bool ok, string message, string action = "")
    {
        if (tab.IsDisposed || tab.Core == null) return;
        try
        {
            tab.Core.PostWebMessageAsJson(JsonOf(new { type = "extResult", ok, message, action }));
        }
        catch { }
    }

    string ExtSpaceOf(Tab tab)
    {
        var sid = tab.SpaceId;
        if (string.IsNullOrEmpty(sid) && _store.Spaces.Count > 0) sid = _space?.Id ?? _store.Spaces[0].Id;
        return sid;
    }

    async Task InstallExtensionFromStoreAsync(Tab tab, string input)
    {
        if (tab.IsDisposed || tab.Core == null) return;
        if (string.IsNullOrWhiteSpace(input))
        {
            SendExtResult(tab, false, "Paste a Chrome Web Store link or a 32-character extension ID.", "install");
            return;
        }
        if (ExtensionService.ParseStoreId(input) == null)
        {
            SendExtResult(tab, false, "That doesn't look like a Chrome Web Store link or extension ID. It should end in 32 letters (a–p).", "install");
            return;
        }
        var sid = ExtSpaceOf(tab);
        if (!_extOps.Add(sid))
        {
            SendExtResult(tab, false, "Another extension change is still running in this space. Wait a moment and try again.", "install");
            return;
        }
        try
        {
            var core = tab.Core;
            if (core == null) return;
            var version = "";
            try { version = core.Environment.BrowserVersionString; } catch { }
            var rec = await _extensions.InstallFromStoreAsync(sid, core.Profile, input, version);
            PushInternalPages();
            SendExtResult(tab, true, $"Installed {rec.Name}", "install");
            ShowToast($"Installed {rec.Name}");
        }
        catch (Exception ex)
        {
            SendExtResult(tab, false, string.IsNullOrWhiteSpace(ex.Message) ? "The extension couldn't be installed." : ex.Message, "install");
        }
        finally
        {
            _extOps.Remove(sid);
        }
    }

    void PickExtensionFolder(Tab tab)
    {
        if (tab.IsDisposed || tab.Core == null) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose an unpacked extension folder",
            Multiselect = false,
        };
        bool? ok;
        try { ok = dlg.ShowDialog(this); } catch { ok = false; }
        if (ok != true || string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            SendExtResult(tab, true, "", "dismiss");
            return;
        }
        _ = InstallExtensionFromFolderAsync(tab, dlg.FolderName);
    }

    async Task InstallExtensionFromFolderAsync(Tab tab, string folder)
    {
        if (tab.IsDisposed || tab.Core == null) return;
        var sid = ExtSpaceOf(tab);
        if (!_extOps.Add(sid))
        {
            SendExtResult(tab, false, "Another extension change is still running in this space. Wait a moment and try again.", "install");
            return;
        }
        try
        {
            var core = tab.Core;
            if (core == null) return;
            var rec = await _extensions.InstallFromFolderAsync(sid, core.Profile, folder);
            PushInternalPages();
            SendExtResult(tab, true, $"Installed {rec.Name}", "install");
            ShowToast($"Installed {rec.Name}");
        }
        catch (Exception ex)
        {
            SendExtResult(tab, false, string.IsNullOrWhiteSpace(ex.Message) ? "That folder couldn't be loaded as an extension." : ex.Message, "install");
        }
        finally
        {
            _extOps.Remove(sid);
        }
    }

    void PickExtensionArchive(Tab tab)
    {
        if (tab.IsDisposed || tab.Core == null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose an extension package",
            Filter = "Extension packages (*.crx, *.zip)|*.crx;*.zip|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        bool? ok;
        try { ok = dlg.ShowDialog(this); } catch { ok = false; }
        if (ok != true || string.IsNullOrWhiteSpace(dlg.FileName))
        {
            SendExtResult(tab, true, "", "dismiss");
            return;
        }
        _ = InstallExtensionFromArchiveAsync(tab, dlg.FileName);
    }

    async Task InstallExtensionFromArchiveAsync(Tab tab, string filePath)
    {
        if (tab.IsDisposed || tab.Core == null) return;
        var sid = ExtSpaceOf(tab);
        if (!_extOps.Add(sid))
        {
            SendExtResult(tab, false, "Another extension change is still running in this space. Wait a moment and try again.", "install");
            return;
        }
        try
        {
            var core = tab.Core;
            if (core == null) return;
            var rec = await _extensions.InstallFromArchiveAsync(sid, core.Profile, filePath);
            PushInternalPages();
            SendExtResult(tab, true, $"Installed {rec.Name}", "install");
            ShowToast($"Installed {rec.Name}");
        }
        catch (Exception ex)
        {
            SendExtResult(tab, false, string.IsNullOrWhiteSpace(ex.Message) ? "That package couldn't be installed." : ex.Message, "install");
        }
        finally
        {
            _extOps.Remove(sid);
        }
    }

    async Task ToggleExtensionAsync(Tab tab, string key, bool enabled)
    {
        if (tab.IsDisposed || tab.Core == null || string.IsNullOrWhiteSpace(key)) return;
        var sid = ExtSpaceOf(tab);
        if (!_extOps.Add(sid))
        {
            SendExtResult(tab, false, "Another extension change is still running in this space. Wait a moment and try again.", "toggle");
            return;
        }
        try
        {
            var core = tab.Core;
            if (core == null) return;
            var rec = await _extensions.SetEnabledAsync(sid, core.Profile, key, enabled);
            PushInternalPages();
            SendExtResult(tab, true, enabled ? $"{rec.Name} is on" : $"{rec.Name} is off", "toggle");
        }
        catch (Exception ex)
        {
            PushInternalPages();
            SendExtResult(tab, false, string.IsNullOrWhiteSpace(ex.Message) ? "Couldn't change that extension." : ex.Message, "toggle");
        }
        finally
        {
            _extOps.Remove(sid);
        }
    }

    async Task RemoveExtensionAsync(Tab tab, string key)
    {
        if (tab.IsDisposed || tab.Core == null || string.IsNullOrWhiteSpace(key)) return;
        var sid = ExtSpaceOf(tab);
        if (!_extOps.Add(sid))
        {
            SendExtResult(tab, false, "Another extension change is still running in this space. Wait a moment and try again.", "remove");
            return;
        }
        try
        {
            var core = tab.Core;
            if (core == null) return;
            var rec = _extensions.FindForSpace(sid, key);
            var name = rec?.Name ?? "Extension";
            await _extensions.RemoveAsync(sid, core.Profile, key);
            PushInternalPages();
            SendExtResult(tab, true, $"Removed {name}", "remove");
            ShowToast($"Removed {name}");
        }
        catch (Exception ex)
        {
            SendExtResult(tab, false, string.IsNullOrWhiteSpace(ex.Message) ? "Couldn't remove that extension." : ex.Message, "remove");
        }
        finally
        {
            _extOps.Remove(sid);
        }
    }

    void OpenExtensionPage(Tab tab, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!url.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return;
        var sid = ExtSpaceOf(tab);
        bool installed = _extensions.ListForSpace(sid)
            .Any(e => string.Equals(e.ExtensionId, u.Host, StringComparison.OrdinalIgnoreCase));
        if (!installed)
        {
            SendExtResult(tab, false, "That extension page belongs to an extension that isn't installed in this space.", "open");
            return;
        }
        _ = CreateNewTabAsync(url);
    }
}
