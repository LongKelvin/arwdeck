
namespace ArwDeck.Core;

public enum AppTheme { System, Light, Dark }

/// <summary>User preferences (persisted by an <see cref="ISettingsStore"/>).</summary>
public sealed class AppSettings
{
    public const string DefaultAccent = "#C8843A"; // darkroom safelight amber (OC filter), muted

    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool UseWindowsAccent { get; set; }
    public string Accent { get; set; } = DefaultAccent;
    public double TileSize { get; set; } = 184;
    /// <summary>Look group the editor opens on (a group name); null = all looks.</summary>
    public string? DefaultLookGroup { get; set; }
    /// <summary>Last used export options, shared by the editor, batch looks and Quick export.</summary>
    public ExportOptions Export { get; set; } = new();
    public AiSettings Ai { get; set; } = new();
}

/// <summary>On-device AI (culling, topics, auto edit).</summary>
public sealed class AiSettings
{
    /// <summary>Run the model on the GPU (DirectML) when possible. Read at start-up.</summary>
    public bool UseGpu { get; set; } = true;
    /// <summary>Smallest share a topic needs to be tagged (0..1); higher = fewer, surer tags.</summary>
    public double TopicThreshold { get; set; } = 0.2;
}

public interface ISettingsStore
{
    AppSettings Current { get; }
    void Save();
}
