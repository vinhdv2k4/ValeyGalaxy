using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Điều khiển nhân vật phụ (Puppet) của người chơi khác:
/// - Nội suy mượt mà vị trí bằng Vector3.Lerp.
/// - Tự động phát hoạt ảnh bước đi khi di chuyển.
/// - Phát lại hành động (cuốc, chém, chặt...) và hiện vật phẩm đang cầm.
/// - Hiển thị Name Tag với tên người chơi trên đầu nhân vật.
/// </summary>
public sealed class RemotePlayerPuppet : MonoBehaviour
{
    private CharacterMotor motor;
    private PlayerAnimationController playerAnimation;
    private PlayerInventory inventory;
    private Vector3 targetPosition;
    private Vector2 targetFacing = Vector2.down;
    private Vector3 lastPosition;
    private int lastActionSeq = -1;
    private float actionUntil;
    private string heldItemId;
    private static readonly List<RemotePlayerPuppet> Shown = new();
    /// <summary>The other farmers drawn on this map right now.</summary>
    internal static IReadOnlyList<RemotePlayerPuppet> Live => Shown;
    internal string HeldItemId => heldItemId;
    /// <summary>The glowing rings worn (516, 517, 527, 888), or 0.</summary>
    internal int LeftGlow { get; private set; }
    internal int RightGlow { get; private set; }
    private PlayerNameTag nameTag;
    private Coroutine eating;

    public string UserId { get; private set; }
    public string DisplayName { get; private set; }

    /// <summary>
    /// Nhân bản từ Local Player trong Scene để giữ nguyên cấu trúc Sprite và Animation, rồi bỏ
    /// mọi thứ điều khiển người chơi cục bộ. Null khi chưa có người chơi cục bộ để nhân bản.
    /// </summary>
    internal static RemotePlayerPuppet Spawn(OnlineGameState template, StartupApiClient.RemotePlayerDto player)
    {
        if (template == null) return null;
        var go = Instantiate(template.gameObject, new Vector3(player.x, player.y, 0f), Quaternion.identity);
        go.name = "RemotePlayer_" + player.name;

        RemoveBehaviour<InputController>(go);
        RemoveBehaviour<NetworkPlayerController>(go);
        RemoveBehaviour<PlayerWarpDetector>(go);
        RemoveBehaviour<OnlineGameState>(go);
        RemoveBehaviour<FishingController>(go);
        RemoveBehaviour<NetworkCharacterStats>(go);
        RemoveBehaviour<PlayerSessionKeeper>(go);
        RemoveBehaviour<AdminPanel>(go);
        RemoveBehaviour<CutsceneDirector>(go);
        RemoveBehaviour<NightResultsMenu>(go);
        // The ice block of a frozen local farmer.
        Transform ice = go.transform.Find("Frozen");
        if (ice != null) Destroy(ice.gameObject);

        // Remote avatars are visual representations, not physical players.
        foreach (var collider in go.GetComponentsInChildren<Collider2D>(true))
            collider.enabled = false;
        var body = go.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            body.linearVelocity = Vector2.zero;
            body.simulated = false;
        }

        var puppet = go.AddComponent<RemotePlayerPuppet>();
        puppet.Initialize(player.userId, string.IsNullOrWhiteSpace(player.name) ? "Nông dân" : player.name);

        // Áp dụng trang phục, kiểu tóc, màu da đúng theo hồ sơ của người chơi đó
        var appearance = go.GetComponent<PlayerAppearance>();
        if (appearance != null && player.farmer != null) appearance.ApplyCreatedFarmer(player.farmer);
        return puppet;
    }

    private static void RemoveBehaviour<T>(GameObject go) where T : Behaviour
    {
        var component = go.GetComponent<T>();
        if (component == null) return;
        component.enabled = false;
        Destroy(component);
    }

    private void Initialize(string playerId, string playerName)
    {
        UserId = playerId;
        DisplayName = playerName;
        motor = GetComponent<CharacterMotor>();
        playerAnimation = GetComponent<PlayerAnimationController>();
        inventory = GetComponent<PlayerInventory>();
        appearance = GetComponent<PlayerAppearance>();
        // The clone copied the local farmer's bag; it must only show what this farmer holds.
        ApplyHeldItem(null, null);
        // It was put with its middle where the farmer stands.
        UpdateTarget(transform.position, Vector2.zero);
        transform.position = targetPosition;
        lastPosition = transform.position;

        nameTag = PlayerNameTag.Create(transform, playerName);
    }

    /// <summary>Hạng được thưởng trên bảng xếp hạng mùa (0 = không có) và danh hiệu Kim Cương, hiển thị trên bảng tên.</summary>
    internal void ApplyHonour(int rank, string title)
    {
        if (nameTag != null) nameTag.SetHonour(rank, title);
    }

    private void OnEnable() => Shown.Add(this);
    private void OnDisable() => Shown.Remove(this);

    // The name tag lives outside the farmer's SortingGroup, so it goes when the farmer does.
    private void OnDestroy()
    {
        if (nameTag != null) Destroy(nameTag.gameObject);
    }

    /// <summary>Where the farmer stands (the point their client reports), and which way they face.</summary>
    public void UpdateTarget(Vector2 pos, Vector2 facing)
    {
        targetPosition = new Vector3(pos.x, pos.y, 0f) + (transform.position - StandingPosition);
        if (facing.sqrMagnitude < 0.01f) return;
        targetFacing = facing;
        if (Time.time >= actionUntil && motor != null) motor.FaceTowards(facing);
    }

    internal Vector3 StandingPosition => motor != null ? motor.StandingPosition : transform.position;

    /// <summary>Hat, boots, the rod's colour, walking or running, and out of energy.</summary>
    internal void ApplyLook(StartupApiClient.RemotePlayerDto player)
    {
        if (appearance != null)
            (appearance.HatId, appearance.BootsId, appearance.RodLevel) = (player.hat, player.boots, player.rodLevel);
        LeftGlow = WorldLightingController.LightRingId(player.leftRing);
        RightGlow = WorldLightingController.LightRingId(player.rightRing);
        if (motor != null) motor.Walking = player.walking;
        if (playerAnimation != null) playerAnimation.SwingsSlowly = player.slowed;
    }

    /// <summary>The frame held: a tool charging, the rod with its bobber and line, a slingshot pulled, the fish held up.</summary>
    internal void ApplyPose(string pose, Vector2 point, OnlineGameState template)
    {
        if (playerAnimation == null) return;
        pose = string.IsNullOrEmpty(pose) ? null : pose;
        bool catching = pose != null && pose.StartsWith(nameof(FarmerAnimationAction.ShowHoldingEdible), StringComparison.Ordinal);
        if (showsCatch && !catching)
        {
            showsCatch = false;
            appearance?.ClearDisplayedItem();
            playerAnimation.StopAction();
        }
        if (catching) pose = null;
        heldPose = pose;
        playerAnimation.ApplyHeldPose(pose);
        FishingController tackle = template == null ? null : template.GetComponent<FishingController>();
        RemoteFishingLine.Apply(gameObject, pose, point, tackle);
        bool aims = pose != null && pose.StartsWith(nameof(FarmerAnimationAction.Slingshot), StringComparison.Ordinal) && point != Vector2.zero;
        if (aims) SlingshotPullView.For(gameObject).Show(HorseRider.Direction(targetFacing), point.normalized,
            (int)(20f * Mathf.Clamp01(point.magnitude - 1f)));
        else if (TryGetComponent(out SlingshotPullView pull)) pull.Hide();
    }

    private PlayerAppearance appearance;
    private string heldPose;
    private bool showsCatch;

    /// <summary>Farmer.CurrentTool / ActiveObject: the item drawn in this farmer's hands.</summary>
    internal void ApplyHeldItem(string itemId, Func<string, ItemData> resolve)
    {
        itemId ??= "";
        if (inventory == null || itemId == heldItemId) return;
        heldItemId = itemId;
        OnlineStack[] held = itemId.Length == 0 || resolve == null ? null : new[]
        {
            new OnlineStack { slot = inventory.SelectedIndex, itemId = itemId, amount = 1 }
        };
        inventory.ReplaceFromServer(held, resolve ?? (_ => null));
    }

    /// <summary>
    /// Replays the other farmer's action when their counter moves (NetEvent0.Fire on
    /// fireToolEvent): the swing, chop, hoe or watering plays once, facing their way.
    /// </summary>
    internal void ApplyAction(int sequence, string actionName, Vector2 facing,
        string actionItemId = null, Func<string, ItemData> resolve = null)
    {
        // First sight, or the other farmer reloaded and restarted counting: nothing to replay.
        if (lastActionSeq < 0 || sequence < lastActionSeq)
        {
            lastActionSeq = sequence;
            return;
        }
        if (sequence == lastActionSeq) return;
        lastActionSeq = sequence;
        if (playerAnimation == null || string.IsNullOrEmpty(actionName) ||
            !Enum.TryParse(actionName, out FarmerAnimationAction action)) return;

        // Eating and drinking replay the whole show-then-eat sequence with the same food.
        if (action is FarmerAnimationAction.Eat or FarmerAnimationAction.Drink)
        {
            Sprite food = string.IsNullOrEmpty(actionItemId) ? null : resolve?.Invoke(actionItemId)?.GetIcon();
            if (eating != null) StopCoroutine(eating);
            targetFacing = Vector2.down;
            eating = StartCoroutine(FarmerEatingSequence.Play(playerAnimation, appearance,
                motor, food, action == FarmerAnimationAction.Drink, actionItemId));
            actionUntil = Time.time + FarmerEatingSequence.Length(action == FarmerAnimationAction.Drink);
            return;
        }

        // The Horse Flute: the tune, then the horse's arrival smoke (FarmerTeam.OnRequestHorseWarp).
        if (action == FarmerAnimationAction.HorseFlute)
        {
            targetFacing = Vector2.down;
            HorseRider.ReplayFlute(gameObject);
            actionUntil = Time.time + 1.6f;
            return;
        }

        ItemData item = string.IsNullOrEmpty(actionItemId) ? null : resolve?.Invoke(actionItemId);
        if (action == FarmerAnimationAction.Emote)
        {
            FarmerEmotes.For(gameObject).Show(actionItemId);
            return;
        }
        if (action == FarmerAnimationAction.ShowHoldingEdible)
        {
            if (item == null || appearance == null) return;
            showsCatch = true;
            appearance.ShowCatchPose(item.GetIcon(), ItemCatalogInfo.ObjectOf(item.itemId).Index);
            return;
        }

        if (facing.sqrMagnitude > 0.01f) targetFacing = facing;
        if (motor != null)
        {
            motor.SetMovement(Vector2.zero);
            motor.FaceTowards(targetFacing);
        }
        // MeleeWeapon.setFarmerAnimating: a swing or a stab is as fast as the weapon.
        float duration = action is FarmerAnimationAction.SwordSwipe or FarmerAnimationAction.Punch
            ? playerAnimation.Play(action, NetworkPlayerController.SwingFrames(inventory?.SelectedItem?.itemData as MeleeWeaponData,
                HorseRider.Direction(targetFacing)), broadcast: false)
            : playerAnimation.Play(action, broadcast: false);
        if (action == FarmerAnimationAction.Harvest)
            FarmerItemIntake.Play(motor, item == null ? null : item.GetIcon(), item != null && item.itemId == heldItemId);
        else if (action == FarmerAnimationAction.Sick) NpcEmote.Play(transform, NpcEmote.Angry);
        else if (action == FarmerAnimationAction.PassOutTired) StartCoroutine(FallAsleep());
        actionUntil = Time.time + Mathf.Max(0.25f, duration);
    }

    /// <summary>FarmerSprite 293: doSleepEmote as frame 4 begins.</summary>
    private System.Collections.IEnumerator FallAsleep()
    {
        yield return new WaitForSeconds(playerAnimation.FrameStart(3));
        NpcEmote.Play(transform, 24);
    }

    private void Update()
    {
        // Nội suy mượt mà về vị trí đích
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * 12f);

        // Tính toán vận tốc để bật hoạt ảnh bước đi
        Vector3 delta = (transform.position - lastPosition) / Mathf.Max(0.0001f, Time.deltaTime);
        lastPosition = transform.position;

        if (motor != null)
        {
            // Hold still while an action plays, as the other farmer did.
            if (Time.time < actionUntil)
            {
                motor.SetMovement(Vector2.zero);
                motor.FaceTowards(targetFacing);
                return;
            }
            if (delta.sqrMagnitude > 0.04f)
            {
                // Walking away ends an action; a pose ends when their client says so, an emote by itself.
                if (playerAnimation != null && heldPose == null && !showsCatch &&
                    playerAnimation.ActiveAction is { } playing && playing != FarmerAnimationAction.Emote) playerAnimation.StopAction();
                motor.SetMovement(new Vector2(delta.x, delta.y).normalized);
                // Pushed back or sideways they still face their own way.
                motor.FaceTowards(targetFacing);
            }
            else
            {
                motor.SetMovement(Vector2.zero);
                motor.FaceTowards(targetFacing);
            }
        }
    }
}
