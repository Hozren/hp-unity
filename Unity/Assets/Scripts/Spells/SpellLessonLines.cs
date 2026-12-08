namespace Hp2.Spells
{
    internal sealed class SpellLessonLines
    {
        internal string[] Intro, Round, Awards, Again, LastChance, Encourage, DoingWell;
        internal string Complete, Final, MoveOn;
        internal static readonly SpellLessonLines[] ByShape =
        {
            // Rictusempra
            new SpellLessonLines {
                Intro = new[] { "PC_Gil_DADARictaTeach_09", "PC_Gil_DADARictaTeach_08", "PC_Gil_DADARictaTeach_19", "PC_Gil_DADARictaTeach_20" },
                Round = new[] { "PC_Gil_DADARictaTeach_14", "PC_Gil_DADARictaTeach_15", "PC_Gil_DADARictaTeach_16" },
                Awards = new[] { "PC_Gil_DADARictaTeach_01", "PC_Gil_DADARictaTeach_02", "PC_Gil_DADARictaTeach_04" },
                Again = new[] { "PC_Gil_DADARictaTeach_28", "PC_Gil_DADARictaTeach_29" },
                LastChance = new[] { "PC_Gil_DADARictaTeach_30" },
                Encourage = System.Array.Empty<string>(),
                DoingWell = new[] { "PC_Gil_DADARictaTeach_23", "PC_Gil_DADARictaTeach_24" },
                Complete = "PC_Gil_DADARictaTeach_00",
                Final = "PC_Gil_DADARictaTeach_12",
                MoveOn = "PC_Gil_DADARictaTeach_13",
            },
            // Skurge
            new SpellLessonLines {
                Intro = new[] { "PC_Flt_CharmSkurgTeach_02", "PC_Flt_CharmSkurgTeach_08", "PC_Flt_CharmSkurgTeach_09", "PC_Flt_CharmSkurgTeach_22" },
                Round = new[] { "PC_Flt_CharmSkurgTeach_17", "PC_Flt_CharmSkurgTeach_18", "PC_Flt_CharmSkurgTeach_19" },
                Awards = new[] { "PC_Flt_CharmSkurgTeach_14", "PC_Flt_CharmSkurgTeach_13", "PC_Flt_CharmSkurgTeach_12" },
                Again = new[] { "PC_Flt_CharmSkurgTeach_04", "PC_Flt_CharmSkurgTeach_05" },
                LastChance = System.Array.Empty<string>(),
                Encourage = new[] { "PC_Flt_CharmSkurgTeach_06" },
                DoingWell = new[] { "PC_Flt_CharmSkurgTeach_07" },
                Complete = "PC_Flt_CharmSkurgTeach_15",
                Final = "PC_Flt_CharmSkurgTeach_23",
                MoveOn = "PC_Flt_CharmSkurgTeach_26",
            },
            // Diffindo
            new SpellLessonLines {
                Intro = new[] { "PC_Spr_HerbDiffTeach_03", "PC_Spr_HerbDiffTeach_13", "PC_Spr_HerbDiffTeach_11", "PC_Spr_HerbDiffTeach_12" },
                Round = new[] { "PC_Spr_HerbDiffTeach_20", "PC_Spr_HerbDiffTeach_21", "PC_Spr_HerbDiffTeach_22" },
                Awards = new[] { "PC_Spr_HerbDiffTeach_17", "PC_Spr_HerbDiffTeach_09", "PC_Spr_HerbDiffTeach_10" },
                Again = new[] { "PC_Spr_HerbDiffTeach_29", "PC_Spr_HerbDiffTeach_31", "PC_Spr_HerbDiffTeach_33" },
                LastChance = new[] { "PC_Spr_HerbDiffTeach_30", "PC_Spr_HerbDiffTeach_32" },
                Encourage = new[] { "PC_Spr_HerbDiffTeach_04", "PC_Spr_HerbDiffTeach_07" },
                DoingWell = new[] { "PC_Spr_HerbDiffTeach_06" },
                Complete = "PC_Spr_HerbDiffTeach_16",
                Final = "PC_Spr_HerbDiffTeach_25",
                MoveOn = "PC_Spr_HerbDiffTeach_28",
            },
            // Spongify
            new SpellLessonLines {
                Intro = new[] { "PC_Gil_SpongeTeach_03", "PC_Gil_SpongeTeach_17", "PC_Gil_SpongeTeach_11", "PC_Gil_SpongeTeach_12" },
                Round = new[] { "PC_Gil_DADARictaTeach_14", "PC_Gil_DADARictaTeach_15", "PC_Gil_DADARictaTeach_16" },
                Awards = new[] { "PC_Gil_SpongeTeach_21", "PC_Gil_SpongeTeach_22", "PC_Gil_SpongeTeach_23" },
                Again = new[] { "PC_Gil_SpongeTeach_32", "PC_Gil_SpongeTeach_33", "PC_Gil_SpongeTeach_34" },
                LastChance = new[] { "PC_Gil_SpongeTeach_35" },
                Encourage = System.Array.Empty<string>(),
                DoingWell = new[] { "PC_Gil_SpongeTeach_30" },
                Complete = "PC_Gil_DADARictaTeach_00",
                Final = "PC_Gil_SpongeTeach_25",
                MoveOn = "PC_Gil_SpongeTeach_28",
            }
        };
    }
}
