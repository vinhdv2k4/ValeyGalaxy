using UnityEngine;

/// <summary>
/// The number that pops out of someone who was hurt (Game1.debrisWeather number debris in the
/// original): red for the farmer, rising and fading over about a second.
/// </summary>
internal sealed class DamageNumber : MonoBehaviour
{
    private const float Lifetime = 0.9f;
    private static Font font;
    private TextMesh text, shadow;
    private float born;
    private Vector3 start;

    internal static void Show(Vector3 position, int amount, Color color)
    {
        if (amount <= 0) return;
        var go = new GameObject("DamageNumber");
        var number = go.AddComponent<DamageNumber>();
        number.start = position;
        number.born = Time.time;
        number.shadow = number.Text(go.transform, "Shadow", amount, new Color(0.15f, 0.05f, 0.05f, 1f), 32000, new Vector3(0.05f, -0.05f, 0f));
        number.text = number.Text(go.transform, "Text", amount, color, 32001, Vector3.zero);
        go.transform.position = position;
    }

    private TextMesh Text(Transform parent, string name, int amount, Color color, int order, Vector3 offset)
    {
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = offset;
        var mesh = go.AddComponent<TextMesh>();
        mesh.font = font;
        mesh.fontSize = 64;
        mesh.characterSize = 0.07f;
        mesh.fontStyle = FontStyle.Bold;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.text = amount.ToString();
        mesh.color = color;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = font.material;
        renderer.sortingOrder = order;
        return mesh;
    }

    private void Update()
    {
        float t = (Time.time - born) / Lifetime;
        if (t >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        // A quick hop up, then a slow drift while it fades.
        transform.position = start + Vector3.up * (0.6f * Mathf.Sin(Mathf.Min(t * 2f, 1f) * Mathf.PI * 0.5f) + 0.25f * t);
        float alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        Fade(text, alpha);
        Fade(shadow, alpha);
    }

    private static void Fade(TextMesh mesh, float alpha)
    {
        if (mesh == null) return;
        Color color = mesh.color;
        color.a = alpha;
        mesh.color = color;
    }
}
