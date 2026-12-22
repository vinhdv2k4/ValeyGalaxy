using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The scene's old character sheet: GameMenuPagesUI draws the page now and takes only the farmer's backgrounds from it.
/// </summary>
public class CharacterSheetUI : MonoBehaviour
{
    [Header("Equipment Slots")]
    [SerializeField] private Image hatSlotImage;
    [SerializeField] private Image leftRingSlotImage;
    [SerializeField] private Image rightRingSlotImage;
    [SerializeField] private Image bootsSlotImage;

    [Header("Player Portrait")]
    [SerializeField] private Image portraitBackgroundImage;
    [SerializeField] private Image characterPreviewImage;
    [SerializeField] private Texture2D portraitDay;
    [SerializeField] private Texture2D portraitNight;
    [SerializeField] private TextMeshProUGUI playerNameText;

    [Header("Farm Stats")]
    [SerializeField] private TextMeshProUGUI farmNameText;
    [SerializeField] private TextMeshProUGUI currentFundsText;
    [SerializeField] private TextMeshProUGUI totalEarningsText;

    [Header("Calendar")]
    [SerializeField] private Button calendarButton;
    [SerializeField] private GameObject calendarTooltip;

    [Header("Pet Section")]
    [SerializeField] private Image petIconImage;
    [SerializeField] private TextMeshProUGUI petNameText;

    /// <summary>Game1.daybg and nightbg, behind the farmer on the inventory and skills pages.</summary>
    internal Texture2D Background(bool night) => night && portraitNight != null ? portraitNight : portraitDay;
}
