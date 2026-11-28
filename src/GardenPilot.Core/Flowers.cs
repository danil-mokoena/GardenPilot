namespace GardenPilot.Core;

// Flowerpot colours. Pomace is a fertilizer that adds one pigment to a growing flower:
// Red Pomace = red, Blue Pomace = blue, Mountain Pomace = yellow. Source: ffxivgardening.com "Flowerpot colors".
// Flowerpots never intercross.
public enum FlowerColor { Default, Red, Blue, Yellow, Orange, Purple, Green, Black, White, Rainbow }

public static class Flowers
{
    public const uint RedPomace = 14011, BluePomace = 14012, MountainPomace = 14013;
    public static readonly IReadOnlyList<uint> Pomaces = [RedPomace, BluePomace, MountainPomace];

    // Furniture rows that are real flowerpots (Riviera, Glade, Oasis); "planters" are decoration.
    public static readonly IReadOnlySet<uint> PotFurniture = new HashSet<uint> { 197051, 197052, 197053 };

    // Pomace needed for each colour, starting from a flower that has had none. Black, White and Rainbow
    // (Pink for cherry blossoms) need all three and then luck: the game picks one of them.
    public static IReadOnlyList<uint> Recipe(FlowerColor color) => color switch
    {
        FlowerColor.Blue => [BluePomace],
        FlowerColor.Yellow => [MountainPomace],
        FlowerColor.Orange => [RedPomace, MountainPomace],
        FlowerColor.Purple => [RedPomace, BluePomace],
        FlowerColor.Green => [BluePomace, MountainPomace],
        FlowerColor.Black or FlowerColor.White or FlowerColor.Rainbow => [RedPomace, BluePomace, MountainPomace],
        _ => [],
    };

    public static bool Random(FlowerColor color) => color is FlowerColor.Black or FlowerColor.White or FlowerColor.Rainbow;

    // Default colour of a flower with no pomace: red, except Viola, Hyacinth and Cosmos (purple) and Daisy (yellow).
    public static FlowerColor Natural(string crop) => crop switch
    {
        "Viola" or "Hyacinth" or "Cosmos" => FlowerColor.Purple,
        "Daisy" => FlowerColor.Yellow,
        _ => FlowerColor.Red,
    };

    // What is still missing for the target colour, given the pomace already applied to this flower.
    public static IReadOnlyList<uint> Missing(FlowerColor target, IEnumerable<uint> applied)
    {
        var done = applied.ToHashSet();
        return Recipe(target).Where(p => !done.Contains(p)).ToList();
    }

    // Colour the applied pigments give (before the luck step for three pigments).
    public static FlowerColor Expected(string crop, IEnumerable<uint> applied)
    {
        var a = applied.ToHashSet();
        bool r = a.Contains(RedPomace), b = a.Contains(BluePomace), y = a.Contains(MountainPomace);
        return (r, b, y) switch
        {
            (false, false, false) => Natural(crop),
            (true, false, false) => FlowerColor.Red,
            (false, true, false) => FlowerColor.Blue,
            (false, false, true) => FlowerColor.Yellow,
            (true, false, true) => FlowerColor.Orange,
            (true, true, false) => FlowerColor.Purple,
            (false, true, true) => FlowerColor.Green,
            _ => FlowerColor.Rainbow, // black, white or rainbow: decided by the game
        };
    }
}
