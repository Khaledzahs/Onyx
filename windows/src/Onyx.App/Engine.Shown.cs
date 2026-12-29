using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the window shows of Mega.</summary>
internal sealed partial class Engine
{
    /// <summary>What Mega did, oldest first. Only to be read.</summary>
    public IReadOnlyList<MegaTask> MegaTasks => Tasks();

    /// <summary>Shows a file of Mega's to the owner. False: it is gone, lies outside of their folder, or nothing opens it.</summary>
    public bool ShowMegaFile(string name)
    {
        try
        {
            if (new MegaGate(Settings.Shared).Place(name) is not { } file || !File.Exists(file)) return false;
            ShowFile(file);
            return true;
        }
        catch (Exception e) { Native.Log("show Mega's file", e); return false; }
    }
}
