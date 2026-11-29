using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WhackySlappy.Core;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.PlayMode
{
    /// <summary>
    /// PlayMode smoke tests: load SampleScene (the code-built arena) and
    /// confirm the runtime bootstraps come up. No player input, no physics
    /// values: the bootstraps (GameBootstrap, NpcBootstrap) run
    /// RuntimeInitializeOnLoadMethod AfterSceneLoad, so tests just load the
    /// scene and poll a bounded number of frames. Also covers the wiring
    /// invariants the bootstraps leave behind: slap audio attach, the score
    /// HUD, and exactly one enabled directional light.
    /// </summary>
    public class SmokeTests
    {
        private const string TestScene = "SampleScene";

        [UnityTest]
        [Timeout(30000)]
        public IEnumerator SampleSceneLoad_CreatesArenaRoot()
        {
            yield return LoadSampleScene();

            // GameBootstrap creates ArenaRoot after the scene loads; give it
            // a few frames to finish its build steps.
            for (int i = 0; i < 5; i++)
                yield return null;

            Assert.IsNotNull(GameObject.Find("ArenaRoot"),
                "GameBootstrap did not create ArenaRoot in scene " + TestScene);
        }

        [UnityTest]
        [Timeout(30000)]
        public IEnumerator SampleSceneLoad_SpawnsAtLeastOneNpc()
        {
            yield return LoadSampleScene();

            // NpcBootstrap adds the NpcSpawner after scene load; its Start()
            // runs the initial spawn burst. Poll for up to ~5 s of frames
            // instead of relying on fixed physics timings.
            NpcController[] npcs = new NpcController[0];
            float deadline = Time.unscaledTime + 5f;
            while (Time.unscaledTime < deadline)
            {
                npcs = Object.FindObjectsByType<NpcController>(FindObjectsSortMode.None);
                if (npcs.Length >= 1)
                    break;
                yield return null;
            }

            Assert.GreaterOrEqual(npcs.Length, 1,
                "No NpcController spawned in scene " + TestScene);
        }

        [UnityTest]
        [Timeout(30000)]
        public IEnumerator BootstrapWiring_AttachesSlapAudioAndNpcVoice()
        {
            yield return LoadSampleScene();

            // SlapBootstrap's one-shot runner was created for the startup
            // scene and destroyed by this test's scene load, so start it
            // again now that GameBootstrap has made a player with a camera
            // pivot. It attaches SlapAudio inside its Update, one pass per
            // frame, so poll a bounded number of frames for the attach.
            WhackySlappy.Slap.SlapBootstrap.Init();
            SlapAudio slapAudio = null;
            for (int frame = 0; frame < 60 && slapAudio == null; frame++)
            {
                slapAudio = Object.FindAnyObjectByType<SlapAudio>();
                if (slapAudio == null)
                    yield return null;
            }

            Assert.IsNotNull(slapAudio,
                "No SlapAudio attached after SlapBootstrap ran in scene " + TestScene);

            // NpcVoice is a static helper, not a component, so it cannot be
            // found in the scene. Its wiring is SlapAudio's Awake copying
            // tuning into its public statics; check those stayed in range.
            Assert.IsTrue(NpcVoice.MinGapSeconds > 0f && NpcVoice.MaxYelpsPerWindow > 0,
                "NpcVoice static tuning out of range after the bootstraps ran");
        }

        [UnityTest]
        [Timeout(30000)]
        public IEnumerator BootstrapWiring_HasScoreHudAndExactlyOneEnabledDirectionalLight()
        {
            yield return LoadSampleScene();

            // EnsureCrosshairOnRoot adds the score HUD to ArenaRoot.
            Assert.IsNotNull(Object.FindAnyObjectByType<ScoreHud>(),
                "No ScoreHud after GameBootstrap ran in scene " + TestScene);

            // Invariant: EnsureSingleSun keeps exactly one enabled
            // directional light in the scene — the one the scene file
            // ships with, or the "Sun" it creates when there is none —
            // and disables plus destroys every other light.
            int enabledDirectional = 0;
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light != null && light.enabled && light.type == LightType.Directional)
                    enabledDirectional++;
            }

            Assert.That(enabledDirectional, Is.EqualTo(1),
                "Expected exactly one enabled directional light in scene "
                + TestScene + ", found " + enabledDirectional);
        }

        /// <summary>
        /// Loads SampleScene (in the build list) and waits for the load to
        /// finish. Asserts the scene actually exists in build settings.
        /// </summary>
        private static IEnumerator LoadSampleScene()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(TestScene, LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Scene " + TestScene + " is not in the build settings.");
            while (!loadOp.isDone)
                yield return null;
            yield return null;

            // The real player build runs these via RuntimeInitializeOnLoadMethod,
            // but that hook fires once per play session, not on the test's scene
            // load, so tests must call the bootstraps themselves. Both calls are
            // idempotent: BuildArena returns early if ArenaRoot exists and Init
            // creates the NpcSpawner only when none exists.
            WhackySlappy.Core.GameBootstrap.BuildArena();
            WhackySlappy.NPC.NpcBootstrap.Init();
        }
    }
}
