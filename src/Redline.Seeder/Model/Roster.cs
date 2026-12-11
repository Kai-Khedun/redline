using Redline.Domain;

namespace Redline.Seeder.Model;

/// <summary>A fictional Durban Breakers FC player. Names are invented; any resemblance to real people is unintended.</summary>
/// <param name="Key">Stable key used by storylines and tests.</param>
/// <param name="FirstName">First name.</param>
/// <param name="LastName">Last name.</param>
/// <param name="Position">Position group (drives GPS priors).</param>
/// <param name="Label">Role label shown in the UI.</param>
/// <param name="Shirt">Shirt number.</param>
/// <param name="DateOfBirth">Date of birth.</param>
/// <param name="Foot">Dominant foot.</param>
/// <param name="HeightCm">Height (cm).</param>
/// <param name="MassKg">Body mass (kg).</param>
/// <param name="DepthRank">1 = first choice in the position group.</param>
/// <param name="InMatchdayPool">False for academy call-ups who train but are not yet selected.</param>
internal sealed record RosterEntry(
    string Key,
    string FirstName,
    string LastName,
    Position Position,
    string Label,
    int Shirt,
    DateOnly DateOfBirth,
    DominantFoot Foot,
    double HeightCm,
    double MassKg,
    int DepthRank,
    bool InMatchdayPool = true);

internal static class Roster
{
    public const string ClubName = "Durban Breakers FC";
    public const string SquadName = "First Team";
    public const string Season = "2026/27";

    // Storyline keys (brief §3).
    public const string Sipho = "sipho";
    public const string Liam = "liam";
    public const string Thabo = "thabo";
    public const string Kayden = "kayden";

    // Supporting cast.
    public const string Mandla = "mandla";   // CM, current calf strain: the reason Sipho is recalled
    public const string Dylan = "dylan";     // declined HRV & wellness consent: no wellness/HRV rows at all
    public const string Jason = "jason";     // withdrew research consent mid-season
    public const string Pieter = "pieter";   // "always answers 3" (exercises the wellness SD floor)
    public const string Ricardo = "ricardo"; // "always answers 3"
    public const string Karabo = "karabo";   // historic ankle sprain
    public const string Kagiso = "kagiso";   // historic adductor strain

    /// <summary>25 players: 3 GK, 4 CB, 4 FB, 6 CM, 4 W, 4 FW. Formation 4-3-3.</summary>
    public static readonly IReadOnlyList<RosterEntry> Players =
    [
        new("ayanda", "Ayanda", "Dlamini", Position.GK, "GK", 1, new(1996, 3, 12), DominantFoot.Right, 191, 86, 1),
        new(Pieter, "Pieter", "van Wyk", Position.GK, "GK", 16, new(1993, 11, 2), DominantFoot.Right, 188, 84, 2),
        new("lwazi", "Lwazi", "Zulu", Position.GK, "GK", 30, new(2004, 7, 19), DominantFoot.Left, 189, 80, 3),

        new("bongani", "Bongani", "Mthembu", Position.CB, "CB", 4, new(1997, 1, 25), DominantFoot.Right, 187, 82, 1),
        new("ruan", "Ruan", "Steyn", Position.CB, "CB", 5, new(1995, 9, 8), DominantFoot.Left, 190, 85, 2),
        new(Kagiso, "Kagiso", "Molefe", Position.CB, "CB", 15, new(2001, 4, 30), DominantFoot.Right, 185, 79, 3),
        new("themba", "Themba", "Nkosi", Position.CB, "CB", 23, new(2003, 12, 14), DominantFoot.Right, 186, 80, 4),

        new(Liam, "Liam", "Petersen", Position.FB, "RB", 2, new(1999, 6, 3), DominantFoot.Right, 178, 73, 1),
        new("siya", "Siya", "Gumede", Position.FB, "LB", 3, new(1998, 2, 17), DominantFoot.Left, 176, 71, 2),
        new("ethan", "Ethan", "Naidoo", Position.FB, "RB", 12, new(2002, 10, 9), DominantFoot.Right, 177, 72, 3),
        new("lebo", "Lebo", "Mabaso", Position.FB, "LB", 22, new(2003, 5, 21), DominantFoot.Left, 175, 70, 4),

        new(Mandla, "Mandla", "Mahlangu", Position.CM, "CM", 6, new(1996, 8, 11), DominantFoot.Right, 181, 76, 1),
        new(Sipho, "Sipho", "Ndlovu", Position.CM, "CM", 8, new(1998, 4, 6), DominantFoot.Right, 179, 74, 2),
        new(Jason, "Jason", "Pillay", Position.CM, "CM", 14, new(2000, 1, 28), DominantFoot.Left, 177, 72, 3),
        new("tshepo", "Tshepo", "Maseko", Position.CM, "CDM", 18, new(1997, 11, 15), DominantFoot.Right, 183, 78, 4),
        new("andile", "Andile", "Ngcobo", Position.CM, "CM", 20, new(2002, 3, 3), DominantFoot.Right, 178, 73, 5),
        new(Ricardo, "Ricardo", "Adams", Position.CM, "CAM", 24, new(1994, 7, 22), DominantFoot.Left, 174, 70, 6),

        new("lunga", "Lunga", "Cele", Position.W, "RW", 7, new(1999, 9, 14), DominantFoot.Left, 172, 67, 1),
        new("marco", "Marco", "Jacobs", Position.W, "LW", 11, new(1997, 12, 1), DominantFoot.Right, 175, 69, 2),
        new("neo", "Neo", "Sithole", Position.W, "RW", 17, new(2001, 6, 26), DominantFoot.Left, 173, 68, 3),
        new(Kayden, "Kayden", "Moodley", Position.W, "LW", 27, new(2009, 5, 14), DominantFoot.Right, 179.1, 68, 4, InMatchdayPool: false),

        new(Thabo, "Thabo", "Mkhize", Position.FW, "ST", 9, new(1996, 10, 18), DominantFoot.Right, 183, 79, 1),
        new("musa", "Musa", "Ntuli", Position.FW, "ST", 10, new(1998, 12, 9), DominantFoot.Right, 180, 77, 2),
        new(Dylan, "Dylan", "September", Position.FW, "ST", 19, new(2000, 2, 14), DominantFoot.Left, 178, 74, 3),
        new(Karabo, "Karabo", "Letsoalo", Position.FW, "ST", 21, new(2003, 8, 5), DominantFoot.Right, 182, 76, 4),
    ];

    /// <summary>Starting XI per position group (4-3-3).</summary>
    public static readonly IReadOnlyList<(Position Position, int Starters, int Bench)> Formation =
    [
        (Position.GK, 1, 1),
        (Position.CB, 2, 1),
        (Position.FB, 2, 1),
        (Position.CM, 3, 2),
        (Position.W, 2, 1),
        (Position.FW, 1, 1),
    ];

    /// <summary>Fictional opponents.</summary>
    public static readonly IReadOnlyList<string> Opponents =
    [
        "Karoo Kestrels", "Tugela Falcons", "Garden Route Mariners", "Highveld Comets",
        "Baobab Valley FC", "Drakensberg Eagles", "Soutpansberg Owls", "Kalahari Suns",
        "Wild Coast Wanderers", "Vaal River Athletic", "Blue Crane United", "Cederberg City",
    ];
}
