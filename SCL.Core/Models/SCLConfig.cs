namespace SCL.Core.Models;

public class SCLConfig
{
    public string JavaPath { get; set; } = string.Empty;
    public string MinecraftDir { get; set; } = string.Empty;
    public string Username { get; set; } = "Player";
    public int MaxMemoryMb { get; set; } = 4096;
    public string Theme { get; set; } = "Dark";
    public List<GameInstance> Instances { get; set; } = [];
    public string LastInstanceId { get; set; } = string.Empty;
    public PlayerAccount? LastAccount { get; set; }
    public List<PlayerAccount> Accounts { get; set; } = [];
    public int WindowX { get; set; } = -1;
    public int WindowY { get; set; } = -1;
    public int WindowWidth { get; set; } = 900;
    public int WindowHeight { get; set; } = 600;
    public bool WindowMaximized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool UseMirror { get; set; } = true;
}
