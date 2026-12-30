namespace SimWorld.Bench
{
    /// <summary>Parsed CLI options shared by every suite.</summary>
    internal sealed class BenchOptions
    {
        public string Suite { get; set; } = "tick";
        public int Pawns { get; set; } = 1000;
        public int Days { get; set; } = 1;
        public int Seed { get; set; } = 12345;
        public int Warmup { get; set; } = 1;
        public int Runs { get; set; } = 3;
        public double GuardSeconds { get; set; } = 120.0;
        public int[] ScalingNs { get; set; } = { 100, 250, 500, 1000, 2500, 5000, 10000 };
        public int[] Subdivisions { get; set; } = { 3, 4, 5, 6 };

        /// <summary>--suite founding: the seeds to found on (default 1 to 40).</summary>
        public int[] Seeds { get; set; } = System.Array.Empty<int>();
        public int[] PathingNs { get; set; } = { 100, 400, 1000 };

        /// <summary>Ticks per trial for the constant-think-tree A/B (--suite interrupts). A tenth of an
        /// in-game day: the A/B is a ratio between three cadences over the same span, so the span only has to
        /// be long enough to be steady and short enough that three cadences x (warmup + runs) trials fit
        /// inside the guard at the Full-tier budget.</summary>
        public int ConstantTreeTicks { get; set; } = 6000;

        /// <summary>Repetitions of the 600-tick hash cycle per trial for --suite phasing. The suite folds tick
        /// t into bucket t % 600 and averages, so this is the sample count behind every bucket: enough
        /// repetitions and the periodic signal separates from per-tick timer noise. 10 is 6,000 ticks, the
        /// same span the constant-tree A/B uses.</summary>
        public int PhasingCycles { get; set; } = 10;
        /// <summary>Population sweep for --suite targets: what finding an enemy costs as N moves. Straddles
        /// TieringTuning.FullTierBudget (500) on both sides, because the claim under test is about the shape
        /// of the curve and a single point has no shape.</summary>
        public int[] TargetNs { get; set; } = { 100, 250, 500, 1000, 2000 };

        /// <summary>Population sweep for --suite targets' whole-tick-loop A/B. A shorter list than
        /// <see cref="TargetNs"/>: a tick-loop trial costs seconds where an isolated scan costs
        /// milliseconds.</summary>
        public int[] TargetTickNs { get; set; } = { 250, 500, 1000 };

        /// <summary>Names to switch off for --suite probe's ablated arm (see <c>SimWorld.Sim.Ablation</c>).
        /// Empty means the probe reports a single baseline instead of a subtraction.</summary>
        public string[] Without { get; set; } = System.Array.Empty<string>();

        /// <summary>Whether --suite tension starts the player alone and lets rivals emerge (the default, and
        /// the same world shape --suite probe uses), or generates a world already full of rival civilizations.
        /// It is a switch rather than a fixed choice because the two answer different halves of the same
        /// question and the crowded one has a measured, reproducible outcome worth keeping reachable — see
        /// that suite's own doc.</summary>
        public bool Solo { get; set; } = true;

        /// <summary>Founding band size for --suite tension. Separate from <see cref="Pawns"/>, which means
        /// something else in every other suite and defaults to a value no founding band should have. The
        /// default is the 25 --suite probe also founds with; that band does not survive a long unwatched run,
        /// which is itself one of that suite's findings, so the size is a knob rather than a constant.</summary>
        public int Band { get; set; } = 25;

        /// <summary>Whether --suite storyteller lets the storyteller's threats fire (the default), or runs the
        /// same world under a difficulty that is Medium in every other respect and allows neither big nor
        /// intro threats. The second is the baseline a threat reading is read against: what the settlement
        /// does to itself over the same days with nobody attacking it.</summary>
        public bool Threats { get; set; } = true;

        /// <summary>--suite layout: the new-game seed string (the host's own by default), how many ticks to
        /// run, and how often to print a brief interim line (0: never).</summary>
        public string LayoutSeed { get; set; } = Suites.LayoutSuite.HostSeed;

        public int LayoutTicks { get; set; } = 60000;

        public int LayoutEvery { get; set; }

        /// <summary>--suite layout: read the god view and the map view every this many ticks, as the host's
        /// renderer does every frame (0, never).</summary>
        public int LayoutViewEvery { get; set; }

        /// <summary>--suite layout: print <see cref="SimWorld.Sim.SimDigest"/> every this many ticks (0, never), to
        /// compare a run line by line with the host's.</summary>
        public int LayoutDigestEvery { get; set; }

        /// <summary>--suite layout: leave the map id counter as it stands, as the host does.</summary>
        public bool LayoutHostCounters { get; set; }

        /// <summary>--suite layout: run the layout this many times in one process, like pressing Play again in
        /// an Editor that does not reload its domain (default 1).</summary>
        public int LayoutPlays { get; set; } = 1;

        /// <summary>--suite arc: days between samples (default 60, one game year).</summary>
        public int ArcEvery { get; set; } = 60;

        /// <summary>--suite arc: name every death, and follow every citizen who took hypothermia
        /// (<see cref="Suites.ExposureWatch"/>). Read-only: the run is the same run without it.</summary>
        public bool DeathDetail { get; set; }

        /// <summary>--suite playstyle: print each letter's whole text instead of its first 220 characters.
        /// Read-only: the run is the same run without it.</summary>
        public bool FullLetters { get; set; }

        /// <summary>--suite arc: time every tick hook, tick list and pawn subsystem (<see cref="SimWorld.Sim.TickProfiler"/>)
        /// and print the table and the accumulator counts after every sample (<see cref="Suites.ProfileReading"/>,
        /// backlog 120). Read-only: the run is the same run without it, apart from those lines and its wall clock.</summary>
        public bool Profile { get; set; }

        /// <summary>--suite arc: "auto" lets a stand-in player issue edicts (<see cref="Suites.EdictStandIn"/>);
        /// "none" (default) issues none, as every arc run before it.</summary>
        public bool AutoEdicts { get; set; }

        /// <summary>--suite arc: "follow" lets a stand-in player set the research the age's conditions name
        /// (<see cref="Suites.ResearchStandIn"/>); "none" (default) leaves research to the town, as every arc run before it.</summary>
        public bool FollowResearch { get; set; }

        /// <summary>For --suite arc: a stand-in player accepts every tribute demand (<c>--tribute pay</c>, backlog 68).</summary>
        public bool PayTribute { get; set; }

        /// <summary>For --suite arc: a stand-in player makes peace whenever a rival's envoys ask (<c>--peace accept</c>);
        /// refuse (default) answers none, so each offer lapses and the war goes on.</summary>
        public bool AcceptPeace { get; set; }

        /// <summary>For --suite arc and playstyle: a stand-in player deals with a loose outlaw band one way short of a posse
        /// (<c>--outlaws pay|pardon|watch</c>, <see cref="Suites.OutlawStandIn"/>); none (default) leaves the band to the
        /// suite's own habits.</summary>
        public string Outlaws { get; set; } = "none";

        /// <summary>Whether <c>--peace</c> was given, so --suite playstyle uses it in place of its style's own answer
        /// (which leaves every peace offer to lapse).</summary>
        public bool PeaceGiven { get; set; }

        /// <summary><c>--style</c>: the stand-in player of <c>--suite playstyle</c> (handsoff, builder, trader,
        /// militarist, rusher, chaotic).</summary>
        public string Style { get; set; } = "handsoff";

        /// <summary>--suite arc: save the whole game to <see cref="SavePath"/> at the end of this day (0: never).
        /// With <c>--days</c> equal to it, the run stops there.</summary>
        public int SaveAtDay { get; set; }

        /// <summary>--suite arc: where <see cref="SaveAtDay"/> writes; --suite resume: the save it loads.</summary>
        public string? SavePath { get; set; }

        /// <summary>--suite resume: the game day (fractional) on which an earthquake is forced, if none came by
        /// itself by then (a loaded game does not replay the original run exactly — some of what people are mid-way
        /// through is not saved — so the storyteller's own quake may not recur).
        /// Negative: none forced.</summary>
        public double QuakeAt { get; set; } = -1;

        /// <summary>--suite resume: the game day on which a hard frost sets in on the seat's map for
        /// <see cref="Days"/> days: two cold snaps at once (-40 C between them; condition offsets add, as RimWorld's
        /// do). The arc's quake-in-a-frost fell in a winter that a resumed run may not be in. Negative: none.</summary>
        public double FrostAt { get; set; } = -1;

        /// <summary>--suite arc and playstyle: the new world's overall temperature, as the player picks it on the
        /// new-game screen (default Normal). The founding tile is chosen for its growing season, so on a Normal world
        /// the seat lands near the equator with no winter; a Cold world puts it on land with one, which is the only
        /// way a bench run reaches a frost-bound field (Dec 15: 44 seeds scanned on Normal, none had a frost).</summary>
        public SimWorld.World.OverallTemperature Temperature { get; set; } = SimWorld.World.OverallTemperature.Normal;

        /// <summary>In-game days on which --suite mapdump writes the settlement's map, e.g. 0,6,20.</summary>
        public int[] CaptureDays { get; set; } = { 0 };

        /// <summary>Directory --suite mapdump writes its JSON into.</summary>
        public string OutDir { get; set; } = "artifacts/maprender";

        public double GuardMs => GuardSeconds * 1000.0;
    }
}
