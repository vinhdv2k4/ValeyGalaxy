using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The scene's old tabs: GameMenuPagesUI draws them now. The fields stay for the scene and its builder.
/// </summary>
public class MenuTabStripUI : MonoBehaviour
{
    [System.Serializable]
    public class TabEntry
    {
        public string tabName;
        public RectTransform tabTransform;
        public Button tabButton;
    }

    [Header("Tabs")]
    [SerializeField] private List<TabEntry> tabs = new();
    [SerializeField] private Button closeButton;
    [SerializeField] private Button extraHammerButton;
    [SerializeField] private float activeTabElevation = 8f;
}
