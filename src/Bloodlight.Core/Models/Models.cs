namespace Bloodlight.Core.Models;

public enum ResultKind
{
    Application,
    File,
    Folder,
    Document,
    Image,
    Video,
    Audio,
    Code,
    Bookmark,
    RunningApp,
    Command,
    Calculator,
    UnitConversion,
    Web,
    Clipboard,
    Snippet,
    Note,
    Emoji,
    DevTool,
    Workflow,
    SshRdp,
    Device,
    Focus,
    Translate,
    SystemStat,
    AIAction
}

public sealed record IndexEntry(
    string Id,
    ResultKind Kind,
    string Name,
    string Path,
    string? Description = null,
    string? Aliases = null,
    long SizeBytes = 0,
    long LastModifiedUtcTicks = 0,
    int LaunchCount = 0
);

public sealed record SearchResultItem(
    string Id,
    ResultKind Kind,
    string Title,
    string Subtitle,
    string Path,
    double Score,
    string Section,
    bool RequiresConfirmation = false,
    string? CorrectionHint = null,
    string? CopyValue = null,
    object? Payload = null
);

public sealed record ResultAction(
    string Id,
    string Title,
    string ShortcutHint,
    bool IsDestructive = false
);
