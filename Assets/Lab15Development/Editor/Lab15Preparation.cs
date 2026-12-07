using System;
using System.Linq;
using Unity.Services.Core.Editor.Environments;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class Lab15Preparation
{
    private const string SessionKey = "Cloud2026.Lab15.Preparation.Status";
    private static readonly Guid Development = new("3b5ac280-eb97-4ffb-8f7a-a1287db3f747");

    static Lab15Preparation() => EditorApplication.delayCall += Deploy;

    private static async void Deploy()
    {
        if (SessionState.GetBool(SessionKey, false)) return;
        SessionState.SetBool(SessionKey, true);
        var api = EnvironmentsApi.Instance;
        Guid? prior = null;
        try
        {
            if (CloudProjectSettings.projectId != "88a3d607-604f-4749-8049-ae1620d2ab30")
                throw new InvalidOperationException("Proyecto distinto de Cloud2026.");
            await api.RefreshAsync();
            prior = api.ActiveEnvironmentId;
            api.SetActiveEnvironment(Development);
            if (api.ActiveEnvironmentId != Development || api.ActiveEnvironmentName != "development")
                throw new InvalidOperationException("El destino no es development.");
            var paths = AssetDatabase.FindAssets("", new[] { "Assets/Lab15Development" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(path => path.EndsWith(".rc", StringComparison.Ordinal)).ToArray();
            if (paths.Length != 5) throw new InvalidOperationException("Se esperaban cinco recursos.");
            Deployments.Instance.DeploymentWindow.OpenWindow();
            var window = Deployments.Instance.DeploymentWindow;
            var items = window.GetFromFiles(paths);
            if (items.Count != paths.Length || items.Any(item => item == null))
                throw new InvalidOperationException("Deployment no encontró todos los recursos.");
            var result = await window.Deploy(items);
            foreach (var item in result.Deployed) Debug.Log($"[Lab15] development | {item.Status.MessageSeverity} | {item.Status.Message} | {item.Status.MessageDetail}");
        }
        catch (Exception error)
        {
            Debug.LogError($"[Lab15] Deployment development: {error.GetType().Name}: {error.Message}");
        }
        finally
        {
            if (prior.HasValue && prior.Value != Development) api.SetActiveEnvironment(prior.Value);
        }
    }
}

