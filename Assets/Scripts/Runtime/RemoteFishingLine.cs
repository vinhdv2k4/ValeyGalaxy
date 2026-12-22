using UnityEngine;

/// <summary>Another farmer's bobber and line (FishingRod.draw), from the rod's state and the bobber's place in their presence.</summary>
[DefaultExecutionOrder(10)]
internal sealed class RemoteFishingLine : MonoBehaviour
{
    private CharacterMotor motor;
    private PlayerAnimationController animationPlayer;
    private SpriteRenderer bobber;
    private LineRenderer line;
    private Vector2 place;
    private bool shown;

    internal static void Apply(GameObject puppet, string pose, Vector2 bobberPlace, FishingController look)
    {
        // The bobber is at (0, 0) of no water: none is out.
        bool wanted = pose != null && pose.StartsWith("Fishing.") && bobberPlace != Vector2.zero;
        if (!puppet.TryGetComponent(out RemoteFishingLine view))
        {
            if (!wanted || look == null) return;
            view = puppet.AddComponent<RemoteFishingLine>();
            look.MakeTackle(out view.bobber, out view.line);
        }
        if (wanted && !view.shown && view.bobber != null) view.bobber.transform.position = bobberPlace;
        view.shown = wanted;
        view.place = bobberPlace;
    }

    private void Awake()
    {
        motor = GetComponent<CharacterMotor>();
        animationPlayer = GetComponent<PlayerAnimationController>();
    }

    private void LateUpdate()
    {
        bool visible = shown && bobber != null && line != null && animationPlayer.Fishing != FishingPose.None;
        if (bobber != null) bobber.gameObject.SetActive(visible);
        if (line != null) line.enabled = visible;
        if (!visible) return;
        bobber.transform.position = Vector3.Lerp(bobber.transform.position, place, Time.deltaTime * 12f);
        bobber.sortingOrder = WorldSortOrder.GetOrder(bobber.transform.position.y, 0f, 10);
        FishingController.FishingState state = animationPlayer.Fishing switch
        {
            FishingPose.Reeling or FishingPose.ReelingHard => FishingController.FishingState.Minigame,
            FishingPose.Pulling => FishingController.FishingState.Reeling,
            FishingPose.BobberOut => FishingController.FishingState.Casting,
            _ => FishingController.FishingState.Waiting
        };
        FishingLineView.Draw(line, FishingRodTip.World(state, motor.StandingPosition, motor.Facing, 4, animationPlayer.ArmOffset.y), bobber.transform.position, state,
            motor.StandingPosition.y, motor.Facing.y > 0.5f);
    }

    private void OnDisable()
    {
        if (bobber != null) bobber.gameObject.SetActive(false);
        if (line != null) line.enabled = false;
    }

    private void OnDestroy()
    {
        if (bobber != null) Destroy(bobber.gameObject);
        if (line != null) Destroy(line.gameObject);
    }
}
