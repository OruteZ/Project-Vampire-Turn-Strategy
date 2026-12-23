using System.Linq;
using NUnit.Framework;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    public class LocalizationTableTests
    {
        [Test]
        public void EveryKeyHasTextInEveryLanguage()
        {
            var missing = (from locale in LocalizationSettings.AvailableLocales.Locales
                           let table = LocalizationSettings.StringDatabase.GetTable(Loc.Table, locale)
                           from entry in table.SharedData.Entries
                           let e = table.GetEntry(entry.Id)
                           where e == null || string.IsNullOrWhiteSpace(e.Value)
                           select locale.Identifier.Code + ":" + entry.Key).ToArray();
            Assert.That(missing, Is.Empty, "empty cells: " + string.Join(", ", missing));
        }

        // Without the Smart flag "{0:josa(이|가)}" prints the name and drops the particle.
        [Test]
        public void EveryTextWithAParticleIsSmart()
        {
            var plain = (from locale in LocalizationSettings.AvailableLocales.Locales
                         from e in ((StringTable)LocalizationSettings.StringDatabase.GetTable(Loc.Table, locale)).Values
                         where e.Value != null && e.Value.Contains(":josa(") && !e.IsSmart
                         select locale.Identifier.Code + ":" + e.Key).ToArray();
            Assert.That(plain, Is.Empty, string.Join(", ", plain));
        }

        [Test]
        public void EveryLocaleNamesItselfAndListsFonts()
        {
            foreach (var locale in LocalizationSettings.AvailableLocales.Locales)
            {
                Assert.That(locale.LocaleName, Is.Not.Empty.And.Not.EqualTo(locale.Identifier.Code));
                var table = (StringTable)LocalizationSettings.StringDatabase.GetTable(Loc.Table, locale);
                Assert.That(table.GetEntry("font.body")?.Value, Is.Not.Empty, locale.Identifier.Code + " font.body");
                Assert.That(table.GetEntry("font.display")?.Value, Is.Not.Empty, locale.Identifier.Code + " font.display");
                Assert.That(table.GetEntry("font.hand")?.Value, Is.Not.Empty, locale.Identifier.Code + " font.hand");
                Assert.That(int.TryParse(table.GetEntry("font.handScale")?.Value, out var percent) && percent > 0, locale.Identifier.Code + " font.handScale");
            }
        }
    }
}
