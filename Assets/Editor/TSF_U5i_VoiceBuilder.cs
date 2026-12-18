using System.Collections.Generic;
using System.IO;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Radio;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U5i: radio voice-over. Builds the voice bank from Assets/Audio/Voice (TSF_VoiceLines.json + the recordings),
    /// stretches each transmission line to fit its recording, and adds the voice players to the scene.
    /// </summary>
    public static class TSF_U5i_VoiceBuilder
    {
        private const string VoiceFolder = "Assets/Audio/Voice";
        private const string BankPath = "Assets/Data/Voice/TSF_VoiceBank.asset";

        [System.Serializable] private class Item { public string id, voice, speaker, text, key, file; public float seconds; }
        [System.Serializable] private class Wrapper { public Item[] items; }

        public static TSF_VoiceBank EnsureBank()
        {
            string jsonPath = VoiceFolder + "/TSF_VoiceLines.json";
            if (!File.Exists(jsonPath)) { Debug.LogError("[TSF U5i] " + jsonPath + " not found."); return null; }
            Wrapper w = JsonUtility.FromJson<Wrapper>("{\"items\":" + File.ReadAllText(jsonPath) + "}");
            var lines = new List<TSF_VoiceLine>();
            int missing = 0;
            foreach (Item it in w.items)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(VoiceFolder + "/" + it.file);
                if (clip == null) missing++;
                lines.Add(new TSF_VoiceLine { id = it.id, key = string.IsNullOrEmpty(it.key) ? it.text : it.key, speaker = it.speaker, subtitle = it.text, clip = clip });
            }
            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder("Assets/Data/Voice")) AssetDatabase.CreateFolder("Assets/Data", "Voice");
            var bank = AssetDatabase.LoadAssetAtPath<TSF_VoiceBank>(BankPath);
            if (bank == null) { bank = ScriptableObject.CreateInstance<TSF_VoiceBank>(); AssetDatabase.CreateAsset(bank, BankPath); }
            bank.SetLines(lines);
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            if (missing > 0) Debug.LogError("[TSF U5i] " + missing + " voice recordings not found in " + VoiceFolder + " (let Unity finish importing, then rebuild).");
            return bank;
        }

        public static void AddToOpenScene()
        {
            TSF_VoiceBank bank = EnsureBank();
            if (bank == null) return;

            GameObject systems = GameObject.Find("TSF_GameSystems");
            if (systems == null) { Debug.LogError("[TSF U5i] TSF_GameSystems not found."); return; }
            var vo = systems.GetComponent<TSF_VoiceOver>();
            if (vo == null) vo = systems.AddComponent<TSF_VoiceOver>();
            vo.Configure(bank); EditorUtility.SetDirty(vo);

            var cues = systems.GetComponent<TSF_RadioVoiceCues>();
            if (cues == null) cues = systems.AddComponent<TSF_RadioVoiceCues>();
            GameObject console = GameObject.Find("TSF_Prop_RadioConsole");
            cues.Configure(Object.FindAnyObjectByType<TSF_GameHud>(), Object.FindAnyObjectByType<TSF_EndingSequence>(), console != null ? console.transform : null);
            EditorUtility.SetDirty(cues);

            var receiver = Object.FindAnyObjectByType<TSF_RadioReceiver>();
            if (receiver != null && receiver.GetComponent<TSF_TransmissionPlayer>() != null)
            {
                var tv = receiver.GetComponent<TSF_TransmissionVoice>();
                if (tv == null) tv = receiver.gameObject.AddComponent<TSF_TransmissionVoice>();
                tv.Configure(bank); EditorUtility.SetDirty(tv);
                FitTransmissionTimings(receiver.Transmissions, bank);
            }
            else Debug.LogWarning("[TSF U5i] Radio receiver / transmission player not found: transmissions stay silent.");

            Debug.Log("[TSF U5i] Radio voice-over added: " + bank.Lines.Count + " lines.");
        }

        /// <summary>Make each subtitle line last at least as long as its recording.</summary>
        private static void FitTransmissionTimings(TSF_TransmissionSet set, TSF_VoiceBank bank)
        {
            if (set == null) return;
            var so = new SerializedObject(set);
            SerializedProperty list = so.FindProperty("transmissions");
            if (list == null) return;
            for (int i = 0; i < list.arraySize; i++)
            {
                var t = list.GetArrayElementAtIndex(i).objectReferenceValue as TSF_Transmission;
                if (t == null) continue;
                var tso = new SerializedObject(t);
                SerializedProperty lines = tso.FindProperty("lines");
                for (int j = 0; lines != null && j < lines.arraySize; j++)
                {
                    SerializedProperty line = lines.GetArrayElementAtIndex(j);
                    string text = line.FindPropertyRelative("text").stringValue;
                    TSF_VoiceLine v = bank.Find(text);
                    if (v == null || v.clip == null) continue;
                    SerializedProperty sec = line.FindPropertyRelative("seconds");
                    sec.floatValue = Mathf.Max(sec.floatValue, v.clip.length + 0.35f);
                }
                tso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(t);
            }
        }
    }
}
