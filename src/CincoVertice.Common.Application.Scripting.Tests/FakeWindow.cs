using System.Drawing;
using CincoVertice.Common.Application.Scripting.Models;

namespace CincoVertice.Common.Application.Scripting.Tests;

/// <summary>A window of <see cref="FakeScriptHost"/>: its title, its program's name and how it is.</summary>
internal sealed class FakeWindow(string title, string process)
{
    public string Title { get; } = title;

    public string Process { get; } = process;

    public ScriptWindowState State { get; set; } = ScriptWindowState.Normal;

    public bool IsOnTop { get; set; }

    public Rectangle Bounds { get; set; } = new(100, 100, 800, 600);
}
