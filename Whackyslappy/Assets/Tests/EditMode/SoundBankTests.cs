using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// EditMode guard for the Resources sound bank: every imported clip
    /// under Assets/_Project/Audio/Ouch and Assets/_Project/Audio/Slap must
    /// be referenced by Resources/SoundBank.asset, so a newly imported wav
    /// cannot silently stay inaudible in game. The bank is parsed as plain
    /// text YAML and matched against the guid line of each clip's .wav.meta,
    /// the same 32-hex identity the bank's object references point at.
    /// </summary>
    public class SoundBankTests
    {
        // 'guid: <32 hex>' lines carry asset identity both in the bank's
        // m_Aouches/m_Slaps references and in each .meta file.
        private static readonly Regex GuidPattern =
            new Regex(@"guid:\s*([0-9a-fA-F]{32})");

        [Test]
        public void SoundBankAsset_ExistsAndCarriesGuidReferences()
        {
            string bankPath = BankPath();
            Assert.IsTrue(File.Exists(bankPath),
                "missing sound bank at " + bankPath);
            Assert.Greater(ReferencedGuids(bankPath).Count, 0);
        }

        [Test]
        public void EveryOuchClipGuid_IsReferencedBySoundBank()
        {
            AssertAllClipGuidsReferenced("_Project", "Audio", "Ouch");
        }

        [Test]
        public void EverySlapClipGuid_IsReferencedBySoundBank()
        {
            AssertAllClipGuidsReferenced("_Project", "Audio", "Slap");
        }

        /// <summary>
        /// Fails listing every wav under folder whose .wav.meta guid does
        /// not appear anywhere in SoundBank.asset (or whose meta has no
        /// guid at all, i.e. was never imported).
        /// </summary>
        private static void AssertAllClipGuidsReferenced(params string[] folderParts)
        {
            string bankPath = BankPath();
            Assert.IsTrue(File.Exists(bankPath),
                "missing sound bank at " + bankPath);
            HashSet<string> bankGuids = new HashSet<string>(ReferencedGuids(bankPath));

            string folder = Path.Combine(CombineDataPath(folderParts));
            string[] metas = Directory.GetFiles(folder, "*.wav.meta");
            if (metas.Length == 0)
                Assert.Fail("no .wav.meta files under " + folder
                    + "; the clip folders must not be empty");

            List<string> missing = new List<string>();
            foreach (string meta in metas)
            {
                Match match = GuidPattern.Match(File.ReadAllText(meta));
                if (!match.Success)
                    Assert.Fail(meta + " has no guid line; the Unity-imported .meta is missing or corrupt");
                if (!bankGuids.Contains(match.Groups[1].Value))
                    missing.Add(Path.GetFileNameWithoutExtension(meta));
            }

            if (missing.Count > 0)
                Assert.Fail(string.Join(", ", missing)
                    + " not referenced by SoundBank.asset; re-run the sound bank builder or add them to the bank");
        }

        private static List<string> ReferencedGuids(string bankFile)
        {
            List<string> guids = new List<string>();
            foreach (Match match in GuidPattern.Matches(File.ReadAllText(bankFile)))
                guids.Add(match.Groups[1].Value);
            return guids;
        }

        private static string BankPath()
        {
            return Path.Combine(CombineDataPath("_Project", "Resources", "SoundBank.asset"));
        }

        /// <summary>
        /// Application.dataPath is the Assets folder of the project the
        /// EditMode test runs in, so the paths hold in any Editor checkout.
        /// </summary>
        private static string[] CombineDataPath(params string[] parts)
        {
            string[] full = new string[parts.Length + 1];
            full[0] = Application.dataPath;
            System.Array.Copy(parts, 0, full, 1, parts.Length);
            return full;
        }
    }
}
