using UnityEngine;

namespace DollFight
{
    // World-space light angles. The belfry and summit cameras look along +Z,
    // while the three stages in DollFight look along -Z.
    internal sealed class StageLighting
    {
        public (Color color, float intensity, float pitch, float yaw) key, rim;
        public (Color color, float intensity) fill;
        public (Color sky, Color equator, Color ground) ambient;
        public (Color tint, float strength) shadow;
        public (Color color, float density) fog;

        public static StageLighting For(string stage) => stage switch
        {
            // Amber light through the nave, cool stained-glass edge.
            "saint-maurice" => new StageLighting
            {
                key = (new Color(1f, .81f, .60f), 1.14f, 44, -43),
                rim = (new Color(.80f, .76f, 1f), .82f, 24, 148),
                fill = (new Color(1f, .95f, .89f), 1.19f),
                ambient = (new Color(.51f, .44f, .58f), new Color(.40f, .32f, .36f), new Color(.32f, .23f, .19f)),
                shadow = (new Color(.64f, .55f, .76f), .68f),
                fog = (new Color(.50f, .39f, .40f), .022f)
            },
            // A break in the clouds above the dial.
            "cloud" => new StageLighting
            {
                key = (new Color(1f, .97f, .91f), 1.06f, 50, 36),
                rim = (new Color(.62f, .92f, 1f), .94f, 20, -140),
                fill = (new Color(.98f, .99f, 1f), 1.08f),
                ambient = (new Color(.53f, .68f, .82f), new Color(.38f, .52f, .66f), new Color(.27f, .33f, .42f)),
                shadow = (new Color(.51f, .67f, .85f), .66f),
                fog = (new Color(.51f, .68f, .80f), .027f)
            },
            // Low sunset across the clay, blue light reflected off the harbour.
            "dohyo" => new StageLighting
            {
                key = (new Color(1f, .75f, .55f), 1.17f, 24, 127),
                rim = (new Color(.63f, .81f, 1f), .87f, 15, -26),
                fill = (new Color(1f, .93f, .88f), 1.22f),
                ambient = (new Color(.57f, .49f, .65f), new Color(.47f, .36f, .45f), new Color(.35f, .26f, .25f)),
                shadow = (new Color(.62f, .55f, .77f), .66f),
                fog = (new Color(.61f, .44f, .48f), .023f)
            },
            // Moonlight from the high vault, warm reflected firelight.
            "orrery" => new StageLighting
            {
                key = (new Color(.78f, .86f, 1f), 1.03f, 66, -146),
                rim = (new Color(1f, .73f, .45f), .82f, 22, 40),
                fill = (new Color(1f, .94f, .90f), 1.24f),
                ambient = (new Color(.39f, .44f, .65f), new Color(.30f, .28f, .42f), new Color(.24f, .17f, .23f)),
                shadow = (new Color(.50f, .52f, .77f), .76f),
                fog = (new Color(.31f, .30f, .49f), .027f)
            },
            // Night Quay is also the default when entering from the title.
            _ => new StageLighting
            {
                key = (new Color(.78f, .91f, 1f), .99f, 42, 145),
                rim = (new Color(.43f, .85f, 1f), .92f, 17, -48),
                fill = (new Color(1f, .94f, .86f), 1.30f),
                ambient = (new Color(.32f, .46f, .61f), new Color(.21f, .32f, .43f), new Color(.13f, .19f, .28f)),
                shadow = (new Color(.45f, .59f, .76f), .73f),
                fog = (new Color(.19f, .32f, .46f), .032f)
            }
        };
    }
}
