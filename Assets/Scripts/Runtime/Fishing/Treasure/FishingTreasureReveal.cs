using System.Collections;
using UnityEngine;

/// <summary>
/// FishingRod.tickUpdate, openChestEndFunction and openTreasureMenuEndFunction: the treasure chest (Cursors 64, 1920) rises
/// out of the farmer's hands, opens with "openChest", and what the server put in it is shown in the chest menu.
/// </summary>
internal static class FishingTreasureReveal
{
    private const float RiseSeconds = 0.5f, FrameSeconds = 0.2f;

    internal static void Show(OnlineFishingTreasure treasure, OnlineGameState online)
    {
        if (treasure?.items == null || treasure.items.Length == 0 || online == null) return;
        online.StartCoroutine(Open(online));
    }

    private static IEnumerator Open(OnlineGameState online)
    {
        var motor = online.GetComponent<CharacterMotor>();
        if (motor != null) motor.IsMovementEnabled = false;
        var chest = new GameObject("FishingTreasure").AddComponent<SpriteRenderer>();
        chest.sortingOrder = WorldSortOrder.GetOrder(online.transform.position.y) + 1;
        try
        {
            Vector3 farmer = online.transform.position;
            chest.sprite = Frame(0);
            for (float time = 0f; time < RiseSeconds; time += Time.deltaTime)
            {
                chest.color = new Color(1f, 1f, 1f, time / RiseSeconds);
                chest.transform.position = farmer + new Vector3(0f, 2f + time * 2f, 0f);
                yield return null;
            }
            GameAudio.Play("openChest");
            chest.color = Color.white;
            chest.transform.position = farmer + new Vector3(0f, 3.0625f, 0f);
            for (int frame = 0; frame < 4; frame++)
            {
                chest.sprite = Frame(frame);
                yield return new WaitForSeconds(FrameSeconds);
            }
        }
        finally
        {
            if (chest != null) Object.Destroy(chest.gameObject);
            if (motor != null) motor.IsMovementEnabled = true;
        }
        online.OpenTreasureChest();
    }

    private static Sprite Frame(int index) =>
        AtlasSprites.FromTop(StardewUiAtlas.Cursors, 64 + index * 32, 1920, 32, 32, new Vector2(0.5f, 0.5f));
}
