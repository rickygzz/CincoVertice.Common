namespace CincoVertice.Common.Application.Scripting.Models;

/// <summary>What dialog.openfile, dialog.savefile and dialog.folder ask for.</summary>
public enum ScriptPathDialog
{
    /// <summary>A file that exists, to open.</summary>
    OpenFile,

    /// <summary>A file to write, which may exist; the dialog asks before one is replaced.</summary>
    SaveFile,

    Folder,
}
