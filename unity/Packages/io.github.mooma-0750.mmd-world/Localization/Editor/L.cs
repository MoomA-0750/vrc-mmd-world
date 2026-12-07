using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MmdWorld.L10n
{
    /// <summary>
    /// エディタの画面の文言を、../ja.json・../en.json から引く。OS の言語が日本語なら日本語、それ以外は英語。
    /// アプリ内の切り替えは作らない（確かめるときだけ、起動の引数 -mmdLang ja|en で指定できる）。
    /// </summary>
    public static class L
    {
        public const string Folder = "Packages/io.github.mooma-0750.mmd-world/Localization";

        static string _language;
        static Dictionary<string, string> _current, _english;

        /// <summary>"ja" か "en"。</summary>
        public static string Language
        {
            get
            {
                if (_language != null) return _language;
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-mmdLang");
                bool japanese = i >= 0 && i + 1 < args.Length ? args[i + 1] == "ja" : Application.systemLanguage == SystemLanguage.Japanese;
                return _language = japanese ? "ja" : "en";
            }
        }

        /// <summary>文言の辞書（キー → 文）。</summary>
        public static Dictionary<string, string> Load(string language)
        {
            var result = new Dictionary<string, string>();
            // 自分で書く、文字列だけの平らな JSON
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.GetFullPath(Folder + "/" + language + ".json")), "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                result[Regex.Unescape(m.Groups[1].Value)] = Regex.Unescape(m.Groups[2].Value);
            return result;
        }

        static string Raw(string key)
        {
            _current ??= Load(Language);
            if (_current.TryGetValue(key, out var text)) return text;
            // 訳の無い文言は英語に戻す
            _english ??= Load("en");
            return _english.TryGetValue(key, out text) ? text : key;
        }

        public static string T(string key) => Raw(key);

        public static string T(string key, params object[] args) => string.Format(Raw(key), args);

        /// <summary>数の入る文。key.one（英語の単数）と key.other を持つ。</summary>
        public static string N(string key, int count, params object[] args) =>
            string.Format(Raw(key + (count == 1 && Language == "en" ? ".one" : ".other")), args);

        public static string Join(IEnumerable<string> items) => string.Join(Raw("common.list_separator"), items);

        public static GUIContent Content(string key) => new GUIContent(Raw(key), Raw(key + ".tooltip"));
    }
}
