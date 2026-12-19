using System;
using Sandbox.Graphics.GUI;
using VRage.Utils;

namespace ProtogenHullView;

/// <summary>The settings window's Discord button: opens the Protogen Systems server's invite.</summary>
internal static class DiscordLink
{
    private const string Url = "https://discord.gg/7385kKGj8T";
    public const string Tip = "Opens the Protogen Systems Discord, for bugs, questions and feature requests.\ndiscord.gg/7385kKGj8T";

    /// <summary>In the Steam overlay, or the web browser (the game asks first) when the overlay is off.</summary>
    public static void Open()
    {
        try { MyGuiSandbox.OpenUrl(Url, UrlOpenMode.SteamOrExternalWithConfirm); }
        catch (Exception e) { MyLog.Default?.WriteLineAndConsole("ProtogenHullView: can't open the Discord link: " + e.Message); }
    }
}
