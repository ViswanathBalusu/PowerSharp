# Transition decks

What PowerPoint writes for each of its slide transitions, and what it reads back (T20.02.08, spec 20 sections 3.8 and 5.7).

The decks are made by `New-TransitionDecks.ps1` in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation, on 2026-12-22. They are not in git: the corpus store holds them as `team-authored/<deck>` with the manual tag `feature:fixture-transitions` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed. `tests/PowerSharp.Conformance/Animation/TransitionObservationTests.cs` compares what PowerSharp reads from every slide with the table at the end.

## Observations

All of them are measured through the object model of PowerPoint or read from the files it saved.

- **Speeds.** `slow` lasts 1.0 s, `med` 0.75 s and `fast` 0.5 s, for each of the 145 effects of the first deck. A transition without `spd` is fast. An effect that is set anew has `spd="slow"` and `p14:dur="2000"`.
- **Prism.** Cube has neither attribute, Rotate `isContent`, Box `isInverted` and Orbit both. The names come from the documentation of `PpEntryEffect` on learn.microsoft.com.
- **Defaults.** PowerPoint omits an attribute with its default value. For the kinds other than `checker`, `comb`, `randomBar`, `pull` and `wipe`, a file edited by hand to have no attribute was opened too, and gave the same value. The defaults are: horizontal for `blinds`, `checker`, `comb`, `randomBar`, `doors` and `window`; left for `cover`, `pull`, `push`, `wipe`, `vortex`, `pan`, `prism` and `glitter`; out for `zoom`, `warp` and `split` (which is horizontal); in for `flythrough` and `shred` (with strips); `lu` for `strips`; `center` for `ripple`; four spokes for `wheel`.
- **Attributes that a file must have.** PowerPoint does not open a file in which `p14:switch`, `p14:flip`, `p14:ferris`, `p14:gallery` or `p14:conveyor` has no `dir`, `p15:prstTrans` has no `prst`, or `p159:morph` has no `option`. So `prst` has no default to observe.
- **Alternate content.** Everything with `p14:dur` is in `mc:AlternateContent`. The choice requires `p14`, `p15` or `p159`, whose namespace is declared on `mc:Choice`. The fallback has the same kind for a kind of ECMA-376 and `p:fade` for every other one, with the same `spd`, `advClick`, `advTm` and sound, and without `p14:dur`. PowerPoint also opens the choices `p15 p14` and `p159 p14`.
- **Order.** `spd`, `p14:dur`, `advClick`, `advTm`; then the effect and `p:sndAc`. Advance settings alone give a `p:transition` without a child.
- **Sound.** `p:stSnd` with `loop="1"` when it repeats, around `p:snd` with `r:embed` and the file name in `name`; `p:endSnd` stops the sound before it. The relationship has the type `audio`.
- **Inheritance.** A slide without `p:transition` reports the transition of its layout, and that of the master when the layout has none (the latter in a copy of transition-master from which the transition of the layout was removed by hand). A slide that is added to a layout with a transition gets a copy of it.

## Not covered

The numbers of strips (2565 to 2568) and split (3585 to 3588) are in the second deck. Of the numbers up to 3975 that the first script tries, PowerPoint refuses the rest. A wheel in reverse with four spokes, the default, cannot be chosen in PowerPoint; it opens such a file but gives the effect no number.

## Slides

| Deck | Slide | PpEntryEffect | Effect element | Kind |
|---|---|---|---|---|
| transitions-all | 1 | 257 | `<p:cut/>` | Cut |
| transitions-all | 2 | 258 | `<p:cut thruBlk="1"/>` | Cut |
| transitions-all | 3 | 513 | `<p:random/>` | Random |
| transitions-all | 4 | 769 | `<p:blinds/>` | Blinds |
| transitions-all | 5 | 770 | `<p:blinds dir="vert"/>` | Blinds |
| transitions-all | 6 | 1025 | `<p:checker/>` | Checker |
| transitions-all | 7 | 1026 | `<p:checker dir="vert"/>` | Checker |
| transitions-all | 8 | 1281 | `<p:cover/>` | Cover |
| transitions-all | 9 | 1282 | `<p:cover dir="u"/>` | Cover |
| transitions-all | 10 | 1283 | `<p:cover dir="r"/>` | Cover |
| transitions-all | 11 | 1284 | `<p:cover dir="d"/>` | Cover |
| transitions-all | 12 | 1285 | `<p:cover dir="lu"/>` | Cover |
| transitions-all | 13 | 1286 | `<p:cover dir="ru"/>` | Cover |
| transitions-all | 14 | 1287 | `<p:cover dir="ld"/>` | Cover |
| transitions-all | 15 | 1288 | `<p:cover dir="rd"/>` | Cover |
| transitions-all | 16 | 1537 | `<p:dissolve/>` | Dissolve |
| transitions-all | 17 | 1793 | `<p:fade thruBlk="1"/>` | Fade |
| transitions-all | 18 | 2049 | `<p:pull/>` | Pull |
| transitions-all | 19 | 2050 | `<p:pull dir="u"/>` | Pull |
| transitions-all | 20 | 2051 | `<p:pull dir="r"/>` | Pull |
| transitions-all | 21 | 2052 | `<p:pull dir="d"/>` | Pull |
| transitions-all | 22 | 2053 | `<p:pull dir="lu"/>` | Pull |
| transitions-all | 23 | 2054 | `<p:pull dir="ru"/>` | Pull |
| transitions-all | 24 | 2055 | `<p:pull dir="ld"/>` | Pull |
| transitions-all | 25 | 2056 | `<p:pull dir="rd"/>` | Pull |
| transitions-all | 26 | 2305 | `<p:randomBar/>` | RandomBar |
| transitions-all | 27 | 2306 | `<p:randomBar dir="vert"/>` | RandomBar |
| transitions-all | 28 | 2817 | `<p:wipe/>` | Wipe |
| transitions-all | 29 | 2818 | `<p:wipe dir="u"/>` | Wipe |
| transitions-all | 30 | 2819 | `<p:wipe dir="r"/>` | Wipe |
| transitions-all | 31 | 2820 | `<p:wipe dir="d"/>` | Wipe |
| transitions-all | 32 | 3073 | `<p:zoom/>` | Zoom |
| transitions-all | 33 | 3074 | `<p:zoom dir="in"/>` | Zoom |
| transitions-all | 34 | 3845 | `<p:circle/>` | Circle |
| transitions-all | 35 | 3846 | `<p:diamond/>` | Diamond |
| transitions-all | 36 | 3847 | `<p:comb/>` | Comb |
| transitions-all | 37 | 3848 | `<p:comb dir="vert"/>` | Comb |
| transitions-all | 38 | 3849 | `<p:fade/>` | Fade |
| transitions-all | 39 | 3850 | `<p:newsflash/>` | Newsflash |
| transitions-all | 40 | 3851 | `<p:plus/>` | Plus |
| transitions-all | 41 | 3852 | `<p:push dir="d"/>` | Push |
| transitions-all | 42 | 3853 | `<p:push/>` | Push |
| transitions-all | 43 | 3854 | `<p:push dir="r"/>` | Push |
| transitions-all | 44 | 3855 | `<p:push dir="u"/>` | Push |
| transitions-all | 45 | 3856 | `<p:wedge/>` | Wedge |
| transitions-all | 46 | 3857 | `<p:wheel spokes="1"/>` | Wheel |
| transitions-all | 47 | 3858 | `<p:wheel spokes="2"/>` | Wheel |
| transitions-all | 48 | 3859 | `<p:wheel spokes="3"/>` | Wheel |
| transitions-all | 49 | 3860 | `<p:wheel/>` | Wheel |
| transitions-all | 50 | 3861 | `<p:wheel spokes="8"/>` | Wheel |
| transitions-all | 51 | 3862 | `<p14:wheelReverse spokes="1"/>` | WheelReverse |
| transitions-all | 52 | 3863 | `<p14:vortex/>` | Vortex |
| transitions-all | 53 | 3864 | `<p14:vortex dir="u"/>` | Vortex |
| transitions-all | 54 | 3865 | `<p14:vortex dir="r"/>` | Vortex |
| transitions-all | 55 | 3866 | `<p14:vortex dir="d"/>` | Vortex |
| transitions-all | 56 | 3867 | `<p14:ripple/>` | Ripple |
| transitions-all | 57 | 3868 | `<p14:ripple dir="ru"/>` | Ripple |
| transitions-all | 58 | 3869 | `<p14:ripple dir="lu"/>` | Ripple |
| transitions-all | 59 | 3870 | `<p14:ripple dir="ld"/>` | Ripple |
| transitions-all | 60 | 3871 | `<p14:ripple dir="rd"/>` | Ripple |
| transitions-all | 61 | 3872 | `<p14:glitter dir="r"/>` | Glitter |
| transitions-all | 62 | 3873 | `<p14:glitter dir="d"/>` | Glitter |
| transitions-all | 63 | 3874 | `<p14:glitter/>` | Glitter |
| transitions-all | 64 | 3875 | `<p14:glitter dir="u"/>` | Glitter |
| transitions-all | 65 | 3876 | `<p14:glitter dir="r" pattern="hexagon"/>` | Glitter |
| transitions-all | 66 | 3877 | `<p14:glitter dir="d" pattern="hexagon"/>` | Glitter |
| transitions-all | 67 | 3878 | `<p14:glitter pattern="hexagon"/>` | Glitter |
| transitions-all | 68 | 3879 | `<p14:glitter dir="u" pattern="hexagon"/>` | Glitter |
| transitions-all | 69 | 3880 | `<p14:gallery dir="l"/>` | Gallery |
| transitions-all | 70 | 3881 | `<p14:gallery dir="r"/>` | Gallery |
| transitions-all | 71 | 3882 | `<p14:conveyor dir="l"/>` | Conveyor |
| transitions-all | 72 | 3883 | `<p14:conveyor dir="r"/>` | Conveyor |
| transitions-all | 73 | 3884 | `<p14:doors dir="vert"/>` | Doors |
| transitions-all | 74 | 3885 | `<p14:doors/>` | Doors |
| transitions-all | 75 | 3886 | `<p14:window dir="vert"/>` | Window |
| transitions-all | 76 | 3887 | `<p14:window/>` | Window |
| transitions-all | 77 | 3888 | `<p14:warp dir="in"/>` | Warp |
| transitions-all | 78 | 3889 | `<p14:warp/>` | Warp |
| transitions-all | 79 | 3890 | `<p14:flythrough/>` | Flythrough |
| transitions-all | 80 | 3891 | `<p14:flythrough dir="out"/>` | Flythrough |
| transitions-all | 81 | 3892 | `<p14:flythrough hasBounce="1"/>` | Flythrough |
| transitions-all | 82 | 3893 | `<p14:flythrough dir="out" hasBounce="1"/>` | Flythrough |
| transitions-all | 83 | 3894 | `<p14:reveal/>` | Reveal |
| transitions-all | 84 | 3895 | `<p14:reveal dir="r"/>` | Reveal |
| transitions-all | 85 | 3896 | `<p14:reveal thruBlk="1"/>` | Reveal |
| transitions-all | 86 | 3897 | `<p14:reveal thruBlk="1" dir="r"/>` | Reveal |
| transitions-all | 87 | 3898 | `<p14:honeycomb/>` | Honeycomb |
| transitions-all | 88 | 3899 | `<p14:ferris dir="l"/>` | Ferris |
| transitions-all | 89 | 3900 | `<p14:ferris dir="r"/>` | Ferris |
| transitions-all | 90 | 3901 | `<p14:switch dir="l"/>` | Switch |
| transitions-all | 91 | 3902 | `<p14:switch dir="r"/>` | Switch |
| transitions-all | 92 | 3903 | `<p14:switch dir="r"/>` | Switch |
| transitions-all | 93 | 3904 | `<p14:switch dir="r"/>` | Switch |
| transitions-all | 94 | 3905 | `<p14:flip dir="l"/>` | Flip |
| transitions-all | 95 | 3906 | `<p14:flip dir="r"/>` | Flip |
| transitions-all | 96 | 3907 | `<p14:flip dir="r"/>` | Flip |
| transitions-all | 97 | 3908 | `<p14:flip dir="r"/>` | Flip |
| transitions-all | 98 | 3909 | `<p14:flash/>` | Flash |
| transitions-all | 99 | 3910 | `<p14:shred/>` | Shred |
| transitions-all | 100 | 3911 | `<p14:shred dir="out"/>` | Shred |
| transitions-all | 101 | 3912 | `<p14:shred pattern="rectangle"/>` | Shred |
| transitions-all | 102 | 3913 | `<p14:shred pattern="rectangle" dir="out"/>` | Shred |
| transitions-all | 103 | 3914 | `<p14:prism/>` | Cube |
| transitions-all | 104 | 3915 | `<p14:prism dir="u"/>` | Cube |
| transitions-all | 105 | 3916 | `<p14:prism dir="r"/>` | Cube |
| transitions-all | 106 | 3917 | `<p14:prism dir="d"/>` | Cube |
| transitions-all | 107 | 3918 | `<p14:prism isContent="1"/>` | Rotate |
| transitions-all | 108 | 3919 | `<p14:prism dir="u" isContent="1"/>` | Rotate |
| transitions-all | 109 | 3920 | `<p14:prism dir="r" isContent="1"/>` | Rotate |
| transitions-all | 110 | 3921 | `<p14:prism dir="d" isContent="1"/>` | Rotate |
| transitions-all | 111 | 3922 | `<p14:prism isInverted="1"/>` | Box |
| transitions-all | 112 | 3923 | `<p14:prism dir="u" isInverted="1"/>` | Box |
| transitions-all | 113 | 3924 | `<p14:prism dir="r" isInverted="1"/>` | Box |
| transitions-all | 114 | 3925 | `<p14:prism dir="d" isInverted="1"/>` | Box |
| transitions-all | 115 | 3926 | `<p14:prism isContent="1" isInverted="1"/>` | Orbit |
| transitions-all | 116 | 3927 | `<p14:prism dir="u" isContent="1" isInverted="1"/>` | Orbit |
| transitions-all | 117 | 3928 | `<p14:prism dir="r" isContent="1" isInverted="1"/>` | Orbit |
| transitions-all | 118 | 3929 | `<p14:prism dir="d" isContent="1" isInverted="1"/>` | Orbit |
| transitions-all | 119 | 3930 | `<p14:pan/>` | Pan |
| transitions-all | 120 | 3931 | `<p14:pan dir="u"/>` | Pan |
| transitions-all | 121 | 3932 | `<p14:pan dir="r"/>` | Pan |
| transitions-all | 122 | 3933 | `<p14:pan dir="d"/>` | Pan |
| transitions-all | 123 | 3934 | `<p15:prstTrans prst="fallOver"/>` | FallOver |
| transitions-all | 124 | 3935 | `<p15:prstTrans prst="fallOver" invX="1"/>` | FallOver |
| transitions-all | 125 | 3936 | `<p15:prstTrans prst="drape"/>` | Drape |
| transitions-all | 126 | 3937 | `<p15:prstTrans prst="drape" invX="1"/>` | Drape |
| transitions-all | 127 | 3938 | `<p15:prstTrans prst="curtains"/>` | Curtains |
| transitions-all | 128 | 3939 | `<p15:prstTrans prst="wind" invX="1"/>` | Wind |
| transitions-all | 129 | 3940 | `<p15:prstTrans prst="wind"/>` | Wind |
| transitions-all | 130 | 3941 | `<p15:prstTrans prst="prestige"/>` | Prestige |
| transitions-all | 131 | 3942 | `<p15:prstTrans prst="fracture"/>` | Fracture |
| transitions-all | 132 | 3943 | `<p15:prstTrans prst="crush"/>` | Crush |
| transitions-all | 133 | 3944 | `<p15:prstTrans prst="peelOff"/>` | PeelOff |
| transitions-all | 134 | 3945 | `<p15:prstTrans prst="peelOff" invX="1"/>` | PeelOff |
| transitions-all | 135 | 3946 | `<p15:prstTrans prst="pageCurlSingle"/>` | PageCurlSingle |
| transitions-all | 136 | 3947 | `<p15:prstTrans prst="pageCurlSingle" invX="1"/>` | PageCurlSingle |
| transitions-all | 137 | 3948 | `<p15:prstTrans prst="pageCurlDouble"/>` | PageCurlDouble |
| transitions-all | 138 | 3949 | `<p15:prstTrans prst="pageCurlDouble" invX="1"/>` | PageCurlDouble |
| transitions-all | 139 | 3950 | `<p15:prstTrans prst="airplane" invX="1"/>` | Airplane |
| transitions-all | 140 | 3951 | `<p15:prstTrans prst="airplane"/>` | Airplane |
| transitions-all | 141 | 3952 | `<p15:prstTrans prst="origami" invX="1"/>` | Origami |
| transitions-all | 142 | 3953 | `<p15:prstTrans prst="origami"/>` | Origami |
| transitions-all | 143 | 3954 | `<p159:morph option="byObject"/>` | Morph |
| transitions-all | 144 | 3955 | `<p159:morph option="byWord"/>` | Morph |
| transitions-all | 145 | 3956 | `<p159:morph option="byChar"/>` | Morph |
| transitions-more | 1 | | `<p:strips/>` | Strips |
| transitions-more | 2 | | `<p:strips dir="ru"/>` | Strips |
| transitions-more | 3 | | `<p:strips dir="ld"/>` | Strips |
| transitions-more | 4 | | `<p:strips dir="rd"/>` | Strips |
| transitions-more | 5 | | `<p:split/>` | Split |
| transitions-more | 6 | | `<p:split dir="in"/>` | Split |
| transitions-more | 7 | | `<p:split orient="vert"/>` | Split |
| transitions-more | 8 | | `<p:split orient="vert" dir="in"/>` | Split |
