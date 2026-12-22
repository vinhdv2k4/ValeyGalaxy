using UnityEngine;

/// <summary>
/// Town.checkAction on a trash can: the lid (Cursors2, by season) hops and lands with dust, a hat's one bounces away; the
/// open can stands under it and five coloured scraps fly out.
/// </summary>
internal static class TrashCanLid
{
    private static readonly Color[] Rainbow =
    {
        Color.red, new Color32(255, 165, 0, 255), new Color32(255, 255, 0, 255), Color.green, Color.cyan,
        new Color32(0, 100, 255, 255), new Color32(152, 96, 255, 255), new Color32(255, 100, 255, 255)
    };

    internal static void Fly(GameLocation map, Vector2Int can, string kind)
    {
        Texture2D sheet = FarmRanchAssets.Instance?.cursors2;
        if (map == null || sheet == null) return;
        bool hat = kind == "hat";
        int season = Mathf.Clamp(FarmDayClock.Instance?.SeasonIndex ?? 0, 0, 3) * 17;
        Vector2 corner = (Vector2)can * 64f;
        int order = WorldSortOrder.GetOrder(WorldSprite.Corner(map).y - can.y - 1f);

        var open = WorldSprite.Add(map, sheet, new RectInt(22 + season, 11, 16, 16), corner + new Vector2(0f, -20f));
        open.FrameMs = hat ? 999999f : 1000f;
        open.SortingOrder = order + 1;

        var lid = WorldSprite.Add(map, sheet, new RectInt(22 + season, 0, 16, 10), corner + new Vector2(0f, -24f));
        lid.FrameMs = hat ? 4000f : 1000f;
        lid.Motion = hat ? new Vector2(4f, -20f)
            : new Vector2(0f, (kind == "crit" ? -7f : Random.Range(-1, 3) + (Random.value < 0.1f ? -2 : 0)) - 8f);
        lid.RotationChange = hat ? 0.4f : 0f;
        lid.Acceleration = new Vector2(0f, 0.7f);
        lid.StopY = corner.y - 24f;
        lid.Shake = hat ? 0f : 1f;
        if (!hat) lid.SortingOrder = order + 2;
        lid.Landed = fell =>
        {
            if (hat) Bounce(lid, fell, corner.y - 24f);
            else
            {
                if (open != null) Object.Destroy(open.gameObject);
                Object.Destroy(lid.gameObject);
                GameAudio.Play("thudStep");
                Dust(map, corner, order + 3);
            }
        };

        for (int i = 0; i < 5; i++)
        {
            var scrap = WorldSprite.Add(map, sheet, new RectInt(22 + Random.Range(0, 4) * 4, 32, 4, 4),
                corner + new Vector2(Random.Range(0, 13), Random.Range(0, 3) - 3) * 4f);
            scrap.FrameMs = 500f;
            scrap.Motion = new Vector2(Random.Range(-2, 3), -5f);
            scrap.Acceleration = new Vector2(0f, 0.4f);
            scrap.SortingOrder = order + 3;
            scrap.Tint = Rainbow[Random.Range(0, Rainbow.Length)];
            scrap.DelayMs = Random.Range(0, 100);
        }
    }

    /// <summary>TemporaryAnimatedSprite.bounce: up again at half the speed until it is too slow, then it fades.</summary>
    private static void Bounce(WorldSprite lid, float fell, float ground)
    {
        fell = (int)fell;
        if (fell <= 1f)
        {
            lid.AlphaFade = 0.01f;
            lid.Motion.x = 0f;
            return;
        }
        lid.Motion = new Vector2(lid.Motion.x / 2f, -fell / 2f);
        lid.RotationChange = lid.Motion.y / 50f;
        lid.Acceleration.y = 0.7f;
        lid.StopY = ground;
        GameAudio.Play("thudStep");
    }

    private static void Dust(GameLocation map, Vector2 corner, int order)
    {
        for (int i = 0; i < 3; i++)
        {
            var dust = WorldSprite.Add(map, StardewUiAtlas.Cursors, new RectInt(372, 1956, 10, 10),
                corner + new Vector2(i * 6, Random.Range(0, 3) - 3) * 4f);
            dust.Tint = new Color32(105, 105, 105, 255);
            dust.Alpha = 0.85f;
            dust.AlphaFade = 0.02f;
            dust.Motion = new Vector2(i * 0.3f - 0.6f, -1f);
            dust.Acceleration = new Vector2(0.002f, 0f);
            dust.FrameMs = 99999f;
            dust.Scale = 3f;
            dust.ScaleChange = 0.02f;
            dust.RotationChange = Random.Range(-5, 6) * Mathf.PI / 256f;
            dust.DelayMs = 50f;
            dust.SortingOrder = order;
        }
    }
}
