// DefinitionsDB.cs
// Unity-side data registry for visuals.
//
// Purpose:
// - Keep all "what prefab/sprite represents this thing?" decisions out of Core logic.
// - Let you swap art without touching simulation/planning.
//
// This ScriptableObject maps:
// - ObjectType -> prefab (or sprite)
// - WordType   -> prefab (or sprite)
//
// For Level 1 you only need Baba + Flag objects and 5 word tiles (Baba, Flag, Is, You, Win).

using System;
using System.Collections.Generic;
using UnityEngine;
using BabaRGS.Core.State;

namespace BabaRGS.UnityView.Data
{
    [CreateAssetMenu(menuName = "BabaRGS/DefinitionsDB", fileName = "DefinitionsDB")]
    public sealed class DefinitionsDB : ScriptableObject
    {
        [Serializable]
        public struct ObjectPrefabEntry
        {
            public ObjectType Type;
            public GameObject Prefab;
        }

        [Serializable]
        public struct WordPrefabEntry
        {
            public WordType Type;
            public GameObject Prefab;
        }

        [Header("Object prefabs (BABA, FLAG, ...)")]
        [SerializeField] private List<ObjectPrefabEntry> objectPrefabs = new();

        [Header("Word tile prefabs (BABA, FLAG, IS, YOU, WIN, ...)")]
        [SerializeField] private List<WordPrefabEntry> wordPrefabs = new();

        // Runtime-built lookup tables for fast access.
        private Dictionary<ObjectType, GameObject> _objMap;
        private Dictionary<WordType, GameObject> _wordMap;

        private void OnEnable()
        {
            BuildMaps();
        }

        private void BuildMaps()
        {
            _objMap = new Dictionary<ObjectType, GameObject>();
            for (int i = 0; i < objectPrefabs.Count; i++)
            {
                var e = objectPrefabs[i];
                if (e.Prefab == null) continue;
                _objMap[e.Type] = e.Prefab;
            }

            _wordMap = new Dictionary<WordType, GameObject>();
            for (int i = 0; i < wordPrefabs.Count; i++)
            {
                var e = wordPrefabs[i];
                if (e.Prefab == null) continue;
                _wordMap[e.Type] = e.Prefab;
            }
        }

        // Object visuals
        public GameObject GetObjectPrefab(ObjectType type)
        {
            if (_objMap == null) BuildMaps();
            return _objMap.TryGetValue(type, out var prefab) ? prefab : null;
        }

        // Word tile visuals
        public GameObject GetWordPrefab(WordType type)
        {
            if (_wordMap == null) BuildMaps();
            return _wordMap.TryGetValue(type, out var prefab) ? prefab : null;
        }
    }
}
