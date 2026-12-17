using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight.Editor
{
    public static class DemoBuild
    {
        public const string ScenePath = "Assets/Scenes/DollFight.unity";
        public static readonly string[] MatchScenes = { ScenePath, "Assets/Scenes/SaintMauriceDuel.unity",
            "Assets/Scenes/CloudDuel.unity", "Assets/AstraUnity/DualCameraGame.unity", "Assets/AstraUnity/SingleCameraGame.unity" };

        public static void OpenScene()
        {
            if (!File.Exists(ScenePath)) { CreateScene(); return; }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("DollFight/Create Duel Demo Scene")]
        public static void CreateScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "DollFight/duel.json")))
                throw new FileNotFoundException("Restore unity/Assets/StreamingAssets/DollFight/duel.json from the repository.");
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var demo = new GameObject("DollFight Demo").AddComponent<DollFightDemo>();
            // Serialized references keep runtime-created materials' shaders
            // in standalone builds; Shader.Find alone gets stripped.
            demo.stageShader = Shader.Find("Standard");
            demo.lineShader = Shader.Find("Unlit/Color");
            if (demo.stageShader == null || demo.lineShader == null)
                throw new InvalidOperationException("Required built-in shaders are missing");
            // Runtime VRM imports have no material assets in the scene for
            // the build pipeline to discover. Preserve their shader variants.
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var included = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (string shaderName in new[] { "VRM10/MToon10", "UniGLTF/UniUnlit" })
            {
                var shader = Shader.Find(shaderName);
                if (shader == null) throw new InvalidOperationException("Missing VRM shader: " + shaderName);
                bool exists = false;
                for (int i = 0; i < included.arraySize; i++)
                    if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader) exists = true;
                if (!exists)
                {
                    int index = included.arraySize++;
                    included.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                }
            }
            graphics.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
            EditorBuildSettings.scenes = Array.ConvertAll(MatchScenes, path => new EditorBuildSettingsScene(path, true));
            EditorSettings.serializationMode = SerializationMode.ForceText;
            EditorSettings.externalVersionControl = "Visible Meta Files";
            PlayerSettings.companyName = "3DDollFight";
            PlayerSettings.productName = "Doll Fight";
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.bundleVersion = "0.10.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.meshDeformation = MeshDeformation.GPUBatched;
            PlayerSettings.graphicsJobs = true;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("DOLLFIGHT_SCENE_CREATED " + ScenePath);
        }

        [InitializeOnLoadMethod]
        static void CheckFirstImport()
        {
            if (!Application.isBatchMode) EditorApplication.delayCall += ValidateStageModels;
        }

        // Shader discovery can lag the first GLB import, leaving no prefab.
        // BuildPipeline otherwise reports success and the player fails at stage load.
        static void ValidateStageModels()
        {
            const string root = "Assets/Resources/DollFight/StageCraft";
            foreach (var path in Directory.GetFiles(root, "*.glb", SearchOption.AllDirectories))
            {
                var asset = path.Replace('\\', '/');
                if (AssetDatabase.LoadAssetAtPath<GameObject>(asset) != null) continue;
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceUpdate |
                        ImportAssetOptions.ForceSynchronousImport);
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(asset) != null) continue;
                }
                throw new InvalidOperationException($"Could not import {asset}. Run Unity with graphics enabled and check Git LFS.");
            }
        }

        [MenuItem("DollFight/Build Windows Demo")]
        public static void BuildWindows()
        {
            // Building an existing project must preserve teammates' scene edits.
            if (!File.Exists(ScenePath)) CreateScene();
            else if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ValidateStageModels();
            foreach (string scene in MatchScenes)
                if (!File.Exists(scene)) throw new FileNotFoundException("Create every selection stage before building", scene);
            EditorBuildSettings.scenes = Array.ConvertAll(MatchScenes, path => new EditorBuildSettingsScene(path, true));
            PlayerSettings.productName = "Doll Fight";
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            // Live scans use D3D12. D3D11 is also compiled for offline RenderTexture recordings.
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Direct3D11 });
            PlayerSettings.meshDeformation = MeshDeformation.GPUBatched;
            PlayerSettings.graphicsJobs = true;
            var arguments = Environment.GetCommandLineArgs();
            int outputOption = Array.IndexOf(arguments, "-dollfightBuildOutput");
            if (outputOption >= 0 && (outputOption + 1 >= arguments.Length || arguments[outputOption + 1].StartsWith("-", StringComparison.Ordinal)))
                throw new ArgumentException("Missing executable path after -dollfightBuildOutput");
            string output = outputOption >= 0 ? Path.GetFullPath(arguments[outputOption + 1]) :
                Path.GetFullPath(Path.Combine(Application.dataPath, Directory.Exists(Path.Combine(Application.dataPath, "../../Game"))
                    ? "../../Game/DollFight.exe" : "../../outputs/arcade-select/DollFight.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = MatchScenes, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Unity build failed: " + report.summary.result);
            Debug.Log("DOLLFIGHT_BUILD_OK " + output);
        }
    }
}
