using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The scene's old bag: GameMenuPagesUI.Inventory draws it now. The fields stay for the scene and its builder.
/// </summary>
public class BackpackGridUI : MonoBehaviour
{
    [Header("Grid References")]
    [SerializeField] private Transform gridContainer;
    [SerializeField] private InventorySlotUI slotPrefab;

    [Header("Hotbar Numbers Row")]
    [SerializeField] private TextMeshProUGUI[] hotbarNumberTexts;

    [Header("Right Side Buttons")]
    [SerializeField] private Button communityCenterButton;
    [SerializeField] private Button organizeButton;
    [SerializeField] private Button trashCanButton;
}
