namespace ArwDeck.Core;

/// <summary>The geometry part of a recipe (rotate, flip, crop): what the edit history records and restores.</summary>
public readonly record struct GeometryState(int Rotation, bool FlipH, bool FlipV, CropRect Crop)
{
    public static GeometryState From(EditSettings s) => new(s.Rotation, s.FlipH, s.FlipV, s.Crop);

    public void ApplyTo(EditSettings s)
    {
        s.Rotation = Rotation; s.FlipH = FlipH; s.FlipV = FlipV; s.Crop = Crop;
    }
}
