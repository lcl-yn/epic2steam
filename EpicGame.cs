namespace Epic2Steam;

internal sealed class EpicGame
{
    public string Title { get; set; } = "";
    public string NamespaceId { get; set; } = "";
    public string ItemId { get; set; } = "";
    public string AppName { get; set; } = "";
    public string ProductId { get; set; } = "";
    public bool Installed { get; set; }
    public string? PortraitUrl { get; set; }
    public string? LandscapeUrl { get; set; }
    public string? LogoUrl { get; set; }
    public string? PortraitMd5 { get; set; }
    public string? LandscapeMd5 { get; set; }

    public string LaunchUri =>
        $"com.epicgames.launcher://apps/{NamespaceId}%3A{ItemId}%3A{AppName}?action=launch&silent=true";
}
