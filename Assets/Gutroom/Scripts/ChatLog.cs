using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    public static class ChatLog
    {
        public struct Entry { public string name, text; public Color color; public float time; }
        public static readonly List<Entry> Lines = new List<Entry>();
        public static System.Action<string> OnLine;

        public static void Add(string name, string text, Color c)
        {
            Lines.Add(new Entry { name = name, text = text, color = c, time = Time.time });
            if (Lines.Count > 60) Lines.RemoveAt(0);
            string s = string.IsNullOrEmpty(name) ? text : name + ": " + text;
            Debug.Log("[Gutroom chat] " + s);
            OnLine?.Invoke(s);
        }
    }
}
