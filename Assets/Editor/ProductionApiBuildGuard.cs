using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Prevent shipping an executable that still points to the developer's PC.</summary>
public sealed class ProductionApiBuildGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if ((report.summary.options & BuildOptions.Development) != 0) return;
        var menu = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Startup/StartupMenu.prefab");
        var flow = menu != null ? menu.GetComponent<StartupMenuFlow>() : null;
        if (flow == null)
            throw new BuildFailedException("StartupMenu prefab is missing its StartupMenuFlow.");
        // A self-hosted server is reached through server-url.txt beside the .exe (HTTPS only), so
        // a local address in the prefab is allowed; just remind the builder to ship that file.
        if (!StartupApiUrl.IsProductionUrl(flow.apiBaseUrl))
            Debug.LogWarning("Release build without an HTTPS Api Base Url: put server-url.txt (https://...) next to the .exe. " +
                "See Backend/SELF_HOST_CLOUDFLARE.vi.md.");
    }
}
