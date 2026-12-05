using System.Collections.Generic;

namespace SliceRing.App.UI;

public sealed class WheelSliceItem
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    /// <summary>Icon-font glyph (see ActionIcons), not an emoji.</summary>
    public string Icon { get; init; } = "";
    /// <summary>File category (Video, Image, ...), used for the slice's colour tab.</summary>
    public string? Category { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? EstimatedOutputText { get; init; }
    public List<WheelSliceItem> SubOptions { get; init; } = new();
    public object? Tag { get; init; }

    /// <summary>Set when the backend this slice needs isn't installed; the slice is dimmed and explains why.</summary>
    public string? MissingBackendHint { get; init; }
    public bool IsUnavailable => MissingBackendHint != null;

    public bool HasSubOptions => SubOptions.Count > 0;
}

public sealed class WheelSelectionResult
{
    public required WheelSliceItem SelectedSlice { get; init; }
    public WheelSliceItem? ParentSlice { get; init; }
    public required IReadOnlyList<string> FilePaths { get; init; }
}
