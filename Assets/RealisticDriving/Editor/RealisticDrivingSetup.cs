using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealisticDriving.EditorTools
{
    /// <summary>
    /// One-time project setup: registers the CityDrive scene in Build Settings, opens it the first
    /// time the project loads, and bakes template materials into Resources so player builds keep
    /// every URP shader variant the runtime material factory uses.
    /// </summary>
    [InitializeOnLoad]
    public static class RealisticDrivingSetup
    {
        const string ScenePath = "Assets/Scenes/CityDrive.unity";
        const string TemplateDir = "Assets/RealisticDriving/Resources/" + MaterialLibrary.TemplateFolder;
        static string OpenedKey { get { return "RD_SceneOpened_" + Application.dataPath.GetHashCode(); } }

        static RealisticDrivingSetup()
        {
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            EnsureBuildSettings();
            EnsureTemplates(false);
            if (!EditorPrefs.GetBool(OpenedKey, false))
            {
                var active = SceneManager.GetActiveScene();
                if (File.Exists(ScenePath) && !active.isDirty && active.path != ScenePath)
                {
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                    Debug.Log("[Realistic Driving] Opened " + ScenePath + ". Press Play to start in the showroom.");
                }
                EditorPrefs.SetBool(OpenedKey, true);
            }
        }

        static void EnsureBuildSettings()
        {
            if (!File.Exists(ScenePath)) return;
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int idx = scenes.FindIndex(s => s.path == ScenePath);
            if (idx == 0 && scenes[0].enabled) return;
            if (idx > 0) scenes.RemoveAt(idx);
            if (idx != 0) scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            else scenes[0] = new EditorBuildSettingsScene(ScenePath, true);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        [MenuItem("Realistic Driving/Open Game Scene", false, 0)]
        static void OpenScene()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Realistic Driving/Play", false, 1)]
        static void Play()
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Realistic Driving/Rebuild Material Templates (for builds)", false, 20)]
        static void RebuildTemplates()
        {
            EnsureTemplates(true);
            Debug.Log("[Realistic Driving] Material templates rebuilt in " + TemplateDir);
        }

        static void EnsureTemplates(bool force)
        {
            bool created = false;
            if (!Directory.Exists(TemplateDir)) Directory.CreateDirectory(TemplateDir);
            foreach (var f in MaterialLibrary.UsedVariants)
            {
                string path = TemplateDir + "/" + MaterialLibrary.VariantKey(f) + ".mat";
                if (!force && File.Exists(path)) continue;
                var shader = Shader.Find((f & LitFeature.ClearCoat) != 0 ? MaterialLibrary.ComplexLitShader : MaterialLibrary.LitShader);
                if (shader == null) continue;
                var m = new Material(shader);
                MaterialLibrary.Configure(m, f);
                CreateOrReplace(m, path);
                created = true;
            }
            string[] particleNames = { "ParticlesUnlit", "ParticlesUnlitAdd" };
            for (int i = 0; i < 2; i++)
            {
                string path = TemplateDir + "/" + particleNames[i] + ".mat";
                if (!force && File.Exists(path)) continue;
                var shader = Shader.Find(MaterialLibrary.ParticlesUnlitShader);
                if (shader == null) continue;
                var m = new Material(shader);
                MaterialLibrary.ConfigureParticles(m, i == 1);
                CreateOrReplace(m, path);
                created = true;
            }
            if (created)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
        }

        static void CreateOrReplace(Material m, string path)
        {
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
        }
    }
}
