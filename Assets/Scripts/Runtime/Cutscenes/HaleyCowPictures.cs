using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Minigames/HaleyCowPictures.cs: black, then every five seconds another photograph of Haley among the cows ("cameraNoise")
/// with the farmer beside her; from the fifth on it all fades away.
/// </summary>
internal sealed class HaleyCowPictures : MonoBehaviour
{
    private const float PictureMs = 5000f, FirstMs = 1000f, FadePerTick = 0.007f;
    private static readonly Vector2 Corner = new(-208f, -248f);
    // Each photograph (104 x 124) is laid over the ones before; the farmer's place in it, frame and direction.
    private static readonly (Vector2 Source, Vector2 Offset, Vector2 Farmer, int Frame, int Facing)[] Photographs =
    {
        (new(0f, 0f), Vector2.zero, new(70f, 66f), 0, 2), (new(104f, 0f), new(16f, 16f), new(64f, 66f), 6, 3),
        (new(0f, 124f), new(-24f, -8f), new(55f, 66f), 89, 3), (new(104f, 124f), Vector2.zero, new(70f, 66f), 94, 2)
    };

    private Texture2D sheet, shadow;
    private PlayerAppearance farmer;
    private string hat;
    private int picture;
    private float left = FirstMs, fade;
    private bool done;

    internal static async Task PlayAsync(LocationManager locations, CancellationToken ct)
    {
        bool winter = SeasonalTextures.CurrentSeason == 3;
        Texture2D sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(winter ? "cowPhotosWinter" : "cowPhotos");
        if (sheet == null) return;
        var game = new GameObject("Haley's cow pictures").AddComponent<HaleyCowPictures>();
        game.sheet = sheet;
        game.shadow = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        game.farmer = locations.LocalFarmer != null ? locations.LocalFarmer.GetComponent<PlayerAppearance>() : null;
        game.hat = LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot?.equipment?.hat;
        try
        {
            locations.SetCutsceneFade(1f, Color.black);
            while (!game.done) await Awaitable.NextFrameAsync(ct);
        }
        finally { if (game != null) Destroy(game.gameObject); }
    }

    private void Update()
    {
        if (picture >= 5) fade += FadePerTick * 60f * Time.unscaledDeltaTime;
        left -= Time.unscaledDeltaTime * 1000f;
        if (left > 0f) return;
        left = PictureMs;
        if (++picture >= 6) done = true;
        else if (picture < 5) GameAudio.Play("cameraNoise");
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        Matrix4x4 before = HudCanvas.Begin(HudCanvas.BarsDepth - 1);
        var screen = new Rect(0f, 0f, HudCanvas.Width, HudCanvas.Height);
        GUI.color = Color.black;
        GUI.DrawTexture(screen, Texture2D.whiteTexture);
        GUI.color = Color.white;
        for (int i = 0; i < Mathf.Min(picture, Photographs.Length); i++)
        {
            var (source, offset, stands, frame, facing) = Photographs[i];
            Vector2 at = screen.center + Corner + offset;
            StardewUiAtlas.DrawSheet(sheet, new Rect(at.x, at.y, 416f, 496f), new Rect(source.x, source.y, 104f, 124f), Color.white);
            at += stands * 4f;
            if (shadow != null)
            {
                Vector2 size = new Vector2(shadow.width, shadow.height) * 4f;
                GUI.DrawTexture(new Rect(at.x + 32f - size.x / 2f, at.y + 120f - size.y / 2f, size.x, size.y), shadow);
            }
            FarmerPortrait.DrawFrame(farmer, hat, at, frame, facing);
        }
        if (fade > 0f)
        {
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(fade));
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        HudCanvas.End(before);
    }
}
