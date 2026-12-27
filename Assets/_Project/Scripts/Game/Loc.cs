using System;
using System.Linq;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.SmartFormat.Core.Extensions;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    public static class Loc
    {
        public const string Table = "Text";

        public static string T(string key, params object[] args)
        {
            for (var i = 0; i < args.Length; i++)
                if (args[i] is Message m) args[i] = Text(m);
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, args, Current);
        }

        // In edit mode nothing selects a locale until someone sets one, so the data editor and tests read the source language.
        public static Locale Current => LocalizationSettings.SelectedLocale ?? LocalizationSettings.ProjectLocale;

        public static string Text(Message m) => m.Key == null ? null : T(m.Key, (object[])m.Args.Clone());

        // Every Hangul syllable the language's texts are written with, the most used first.
        public static string Syllables() => string.Concat(LocalizationSettings.StringDatabase.GetTable(Table, Current).Values
            .SelectMany(v => v.Value ?? "").Where(c => c >= '가' && c <= '힣').GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key));
    }

    [Serializable, DisplayName("Korean Josa")]
    public class JosaFormatter : FormatterBase
    {
        public override string[] DefaultNames => new[] { "josa" };

        // {0:josa(이|가)}: the particle after a final consonant first, then the one after a vowel. A digit goes by how it is read (2 이, 4 사, 5 오, 9 구 end in a vowel); any other ending takes the first.
        public override bool TryEvaluateFormat(IFormattingInfo info)
        {
            var pair = info.FormatterOptions.Split('|');
            if (pair.Length != 2) return false;
            var word = info.CurrentValue?.ToString() ?? "";
            info.Write(word + Pick(word, pair[0], pair[1]));
            return true;
        }

        public static string Pick(string word, string withFinal, string withoutFinal)
        {
            if (word.Length == 0) return withoutFinal;
            var ch = word[word.Length - 1];
            if (ch >= '0' && ch <= '9') return "2459".IndexOf(ch) < 0 ? withFinal : withoutFinal;
            if (ch < 0xAC00 || ch > 0xD7A3) return withFinal;
            return (ch - 0xAC00) % 28 != 0 ? withFinal : withoutFinal;
        }
    }
}
