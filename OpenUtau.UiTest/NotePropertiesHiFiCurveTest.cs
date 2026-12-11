using System.Collections.Generic;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Pipeline;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using ReactiveUI;
using Xunit;
using Format = OpenUtau.Core.Format;

namespace OpenUtau.UiTest {
    public class NotePropertiesHiFiCurveTest {
        [Fact]
        public void ResettingSelectedNoteWithGlobalOffsetKeepsEffectiveDefault() => HeadlessUi.Run(() => {
            MainWindowTest.InitCore();
            var original = DocManager.Inst.Project;
            var project = Format.Ustx.Create();
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(project));
            try {
                var track = project.tracks[0];
                track.RendererSettings.renderer = Renderers.HIFIUTAU;
                var part = new UVoicePart { trackNo = 0, duration = 960 };
                var note = UNote.Create();
                note.position = 0;
                note.duration = 480;
                note.tone = 60;
                note.pitch.AddPoint(new PitchPoint(0, 0, PitchPointShape.io));
                note.pitch.AddPoint(new PitchPoint(40, 0, PitchPointShape.io));
                part.notes.Add(note);
                project.parts.Add(part);

                var descriptor = project.expressions[Format.Ustx.TENC];
                const float globalValue = 70;
                part.hifiUtauGlobalValues = new Dictionary<string, float> {
                    [descriptor.abbr] = globalValue,
                };
                var curve = new UCurve(descriptor);
                curve.xs.AddRange(new[] { 0, 480 });
                curve.ys.AddRange(new[] { 60, 60 });
                part.curves.Add(curve);

                var viewModel = new NotePropertiesViewModel();
                viewModel.LoadPart(part);
                var selection = new NoteSelectionViewModel();
                selection.Add(note);
                MessageBus.Current.SendMessage(new NotesSelectionEvent(selection));

                DocManager.Inst.StartUndoGroup("command.exp.edit");
                NotePropertiesViewModel.PanelControlPressed = true;
                try {
                    viewModel.SetNumericalExpressionsChanges(descriptor.abbr, descriptor.CustomDefaultValue);
                } finally {
                    NotePropertiesViewModel.PanelControlPressed = false;
                    DocManager.Inst.EndUndoGroup();
                }

                var effectiveCurve = CurveSource.FromHiFiUtauNoteValues(
                    project, track, part, descriptor, curve.xs, curve.ys);
                Assert.NotNull(effectiveCurve);
                Assert.Equal(descriptor.CustomDefaultValue, effectiveCurve.Sample(240));
            } finally {
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(original));
            }
        });

        [Fact]
        public void ClearingSelectedNoteWithGlobalOffsetKeepsEffectiveDefault() => HeadlessUi.Run(() => {
            MainWindowTest.InitCore();
            var original = DocManager.Inst.Project;
            var project = Format.Ustx.Create();
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(project));
            try {
                var track = project.tracks[0];
                track.RendererSettings.renderer = Renderers.HIFIUTAU;
                var part = new UVoicePart { trackNo = 0, duration = 960 };
                var note = UNote.Create();
                note.position = 0;
                note.duration = 480;
                note.tone = 60;
                note.pitch.AddPoint(new PitchPoint(0, 0, PitchPointShape.io));
                note.pitch.AddPoint(new PitchPoint(40, 0, PitchPointShape.io));
                part.notes.Add(note);
                project.parts.Add(part);

                var descriptor = project.expressions[Format.Ustx.TENC];
                const float globalValue = 70;
                part.hifiUtauGlobalValues = new Dictionary<string, float> {
                    [descriptor.abbr] = globalValue,
                };
                var curve = new UCurve(descriptor);
                curve.xs.AddRange(new[] { 0, 480 });
                curve.ys.AddRange(new[] { 60, 60 });
                part.curves.Add(curve);

                var viewModel = new NotePropertiesViewModel();
                viewModel.LoadPart(part);
                var selection = new NoteSelectionViewModel();
                selection.Add(note);
                MessageBus.Current.SendMessage(new NotesSelectionEvent(selection));

                DocManager.Inst.StartUndoGroup("command.exp.edit");
                NotePropertiesViewModel.PanelControlPressed = true;
                try {
                    viewModel.SetNumericalExpressionsChanges(descriptor.abbr, null);
                } finally {
                    NotePropertiesViewModel.PanelControlPressed = false;
                    DocManager.Inst.EndUndoGroup();
                }

                var effectiveCurve = CurveSource.FromHiFiUtauNoteValues(
                    project, track, part, descriptor, curve.xs, curve.ys);
                Assert.NotNull(effectiveCurve);
                Assert.Equal(descriptor.CustomDefaultValue, effectiveCurve.Sample(240));
            } finally {
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(original));
            }
        });
    }
}
