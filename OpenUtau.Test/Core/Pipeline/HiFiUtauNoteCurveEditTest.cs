using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.HiFiUtau;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.Pipeline {
    public class HiFiUtauNoteCurveEditTest {
        static (UProject project, UTrack track, UVoicePart part) Fixture() {
            var fixture = PhraseSourceHashTest.BuildFixture(new HiFiUtauRenderer());
            fixture.track.RendererSettings.renderer = Renderers.HIFIUTAU;
            fixture.part.curves.Clear();
            foreach (var note in fixture.part.notes) {
                note.phonemeIndexes = new[] { 0 };
            }
            return fixture;
        }

        [Theory]
        [InlineData(Format.Ustx.XSY, 40, 10)]
        [InlineData(Format.Ustx.VOIC, 60, 90)]
        public void LocalTargetCompensatesForGlobalOffsetAndSupportsUndo(string abbr, int global, int target) {
            var (project, track, part) = Fixture();
            if (!project.expressions.ContainsKey(abbr)) {
                project.RegisterExpression(new UExpressionDescriptor("voicing", abbr, 0, 100, 100) {
                    type = UExpressionType.Curve,
                });
            }
            var descriptor = project.expressions[abbr];
            new SetGlobalCurveCommand(project, part, abbr, global).Execute();
            var note = part.notes.First();
            var curve = part.curves.Single();
            var originalXs = curve.xs.ToArray();
            var originalYs = curve.ys.ToArray();
            var commands = HiFiUtauNoteCurveEdit.CreateCommands(project, track, part, descriptor,
                new[] { (note, 0, 480) }, target);

            foreach (var command in commands) {
                command.Execute();
            }
            AssertTarget();
            foreach (var command in commands.AsEnumerable().Reverse()) {
                command.Unexecute();
            }
            Assert.Equal(originalXs, curve.xs);
            Assert.Equal(originalYs, curve.ys);
            Assert.Null(note.GetExpressionNoteHas(project, track, abbr)[0]);
            foreach (var command in commands) {
                command.Execute();
            }
            AssertTarget();

            void AssertTarget() {
                var effective = CurveSource.FromHiFiUtauNoteValues(project, track, part, descriptor, curve.xs, curve.ys);
                Assert.Equal(target, effective.Sample(240));
                Assert.Equal(global, effective.Sample(600));
                var phrase = RenderPhrase.CreateSource(project, track, part, 1).BuildPhrases().First();
                var rendered = abbr == Format.Ustx.XSY ? phrase.xsy : phrase.voicing;
                Assert.Equal(target, rendered[(240 + phrase.leading) / UCurve.interval]);
            }
        }

        [Theory]
        [InlineData(0, 80, 50)]
        [InlineData(80, 0, 30)]
        public void AdjacentNoteValuesRecoverAfterClippingAndRoundTrip(int first, int second, int target) {
            var (project, track, part) = Fixture();
            var descriptor = project.expressions[Format.Ustx.XSY];
            var a = part.notes.ElementAt(0);
            var b = part.notes.ElementAt(1);
            a.SetExpression(project, track, descriptor.abbr, new float?[] { first });
            b.SetExpression(project, track, descriptor.abbr, new float?[] { second });
            var ranges = new[] { (a, 0, 480), (b, 480, 960) };
            foreach (var command in HiFiUtauNoteCurveEdit.CreateCommands(project, track, part, descriptor, ranges, target)) {
                command.Execute();
            }
            float rawSecond = second + target - first;
            Assert.Equal(rawSecond, b.GetExpressionNoteHas(project, track, descriptor.abbr)[0]);
            Assert.Equal(rawSecond, b.Clone().phonemeExpressions.Single().value);
            var serialized = Yaml.DefaultSerializer.Serialize(b);
            var restored = Yaml.DefaultDeserializer.Deserialize<UNote>(serialized);
            restored.AfterLoad(project, track, part);
            Assert.Equal(rawSecond, restored.Clone().phonemeExpressions.Single().value);
            var effective = CurveSource.FromHiFiUtauNoteValues(project, track, part, descriptor, new List<int>(), new List<int>());
            Assert.Equal(System.Math.Clamp((int)rawSecond, 0, 100), effective.Sample(600));

            // Use the reloaded note to verify that persistence also preserves recoverability.
            b.phonemeExpressions = restored.phonemeExpressions;
            foreach (var command in HiFiUtauNoteCurveEdit.CreateCommands(project, track, part, descriptor, ranges, first)) {
                command.Execute();
            }
            Assert.Equal(first, a.GetExpressionNoteHas(project, track, descriptor.abbr)[0] ?? descriptor.CustomDefaultValue);
            Assert.Equal(second, b.GetExpressionNoteHas(project, track, descriptor.abbr)[0] ?? descriptor.CustomDefaultValue);
        }

        [Fact]
        public void TrackDefaultIsUsedForGlobalOffsetDuringRendering() {
            var (project, track, part) = Fixture();
            var descriptor = project.expressions[Format.Ustx.TENC].Clone();
            descriptor.CustomDefaultValue = 20;
            track.TrackExpressions.Add(descriptor);
            part.hifiUtauGlobalValues = new Dictionary<string, float> { [descriptor.abbr] = 70 };
            part.curves.Add(new UCurve(descriptor) {
                xs = new List<int> { 100, 200 }, ys = new List<int> { 60, 60 },
            });
            var phrase = RenderPhrase.CreateSource(project, track, part, 1).BuildPhrases().First();
            Assert.Equal(100, phrase.tension[(150 + phrase.leading) / UCurve.interval]);
            Assert.Equal(70, phrase.tension[(600 + phrase.leading) / UCurve.interval]);
            Assert.False(phrase.tensionCurveActive[(600 + phrase.leading) / UCurve.interval]);
            Assert.Equal(70, phrase.phones[1].tension);
        }

        [Fact]
        public void NoteOverridesOnlyActivateTheirOwnRanges() {
            var (project, track, part) = Fixture();
            var descriptor = project.expressions[Format.Ustx.TENC];
            part.notes.First().SetExpression(project, track, descriptor.abbr, new float?[] { 35 });
            part.notes.ElementAt(2).SetExpression(project, track, descriptor.abbr, new float?[] { 45 });
            var phrases = RenderPhrase.CreateSource(project, track, part, 1).BuildPhrases();
            var phrase = phrases.First();
            Assert.True(phrase.tensionCurveActive[phrase.leading / UCurve.interval]);
            Assert.False(phrase.tensionCurveActive[(600 + phrase.leading) / UCurve.interval]);
            var nextPhrase = phrases.Last();
            Assert.True(nextPhrase.tensionCurveActive[nextPhrase.leading / UCurve.interval]);
        }

        [Fact]
        public void PhonemizerFallbackIncludesGlobalOffsetOutsideManualCurve() {
            var (project, track, part) = Fixture();
            var descriptor = project.expressions[Format.Ustx.TENC];
            part.hifiUtauGlobalValues = new Dictionary<string, float> { [descriptor.abbr] = 70 };
            part.notes.First().SetExpression(project, track, descriptor.abbr, new float?[] { 35 });
            part.notes.ElementAt(1).phonemizerExpressions.Add(new UExpression(descriptor) { index = 0, value = 60 });
            var phrase = RenderPhrase.CreateSource(project, track, part, 1).BuildPhrases().First();
            Assert.False(phrase.tensionCurveActive[(600 + phrase.leading) / UCurve.interval]);
            Assert.Equal(80, phrase.phones[1].tension);
        }

        [Fact]
        public void NumericalExpressionsStillClampStoredValues() {
            var descriptor = new UExpressionDescriptor("volume", "vol", 0, 100, 100);
            Assert.Equal(100, new UExpression(descriptor) { value = 130 }.value);
            Assert.Equal(0, new UExpression(descriptor) { value = -30 }.value);
        }
    }
}
