using System.Linq;
using System.Text.RegularExpressions;
using MmdWorld.L10n;
using NUnit.Framework;

namespace MmdWorld.Vmd.Tests
{
    public class LocalizationTests
    {
        [Test]
        public void JapaneseAndEnglishHaveTheSameKeysAndPlaceholders()
        {
            var ja = L.Load("ja");
            var en = L.Load("en");
            Assert.That(ja.Count, Is.GreaterThan(300));
            Assert.That(en.Keys, Is.EquivalentTo(ja.Keys));
            string Holes(string text) => string.Join(",", Regex.Matches(text, @"\{\d+").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(v => v));
            foreach (var key in ja.Keys)
                Assert.That(Holes(en[key]), Is.EqualTo(Holes(ja[key])), key);
            Assert.That(ja["world.open_join"], Is.EqualTo("空き\n（押して参加）"), "改行を含む文が読める");
        }
    }
}
