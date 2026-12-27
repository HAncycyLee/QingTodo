using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace QingTodo
{
    internal sealed partial class Widget
    {
        private Todo current;
        private TextBox noteTitle, notes;
        private TextBlock saveStatus;
        private readonly DispatcherTimer noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private double homeHeight, homeTop, homeLeft, listOffset;

        private void SetUpDetails()
        {
            noteTitle = Get<TextBox>("NoteTitle");
            notes = Get<TextBox>("Notes");
            saveStatus = Get<TextBlock>("SaveStatus");
            noteTitle.TextChanged += NoteChanged;
            notes.TextChanged += NoteChanged;
            notes.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(
                delegate { UpdateJumpButton(); }));
            noteTimer.Tick += delegate { SaveNote(); };
            ButtonFor("Back").Click += delegate { GoBack(); };
            ButtonFor("Append").Click += delegate { GoToEnd(); };
            ButtonFor("DetailPin").Click += delegate { TogglePin(); };
            Get<Grid>("Details").PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape || (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.Control))
                {
                    e.Handled = true;
                    GoBack();
                }
                else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    e.Handled = true;
                    SaveNote();
                }
                else if (e.Key == Key.Return && noteTitle.IsKeyboardFocused)
                {
                    e.Handled = true;
                    notes.Focus();
                }
            };
            Window.Deactivated += delegate { if (noteTimer.IsEnabled) SaveNote(); };
        }

        // Keep the WPF undo stack for one task only, even when two titles match.
        private static void LoadEditor(TextBox box, string text)
        {
            box.IsUndoEnabled = false;
            box.Text = text ?? "";
            box.IsUndoEnabled = true;
            box.CaretIndex = 0;
            box.ScrollToHome();
        }

        private void OpenDetails(Todo item)
        {
            if (current != null || !board.Items.Contains(item)) return;
            homeHeight = Window.Height;
            homeTop = Window.Top;
            homeLeft = Window.Left;
            listOffset = scroller.VerticalOffset;
            LoadEditor(noteTitle, item.Text);
            LoadEditor(notes, item.Notes);
            current = item;
            LabelPriority(ButtonFor("DetailPriority"), current.Priority);
            saveStatus.Text = String.IsNullOrEmpty(item.Notes) ? "自动保存" : "已保存";
            NoteHints();
            Get<Grid>("Page").Visibility = Visibility.Collapsed;
            Get<Grid>("Details").Visibility = Visibility.Visible;
            Window.MinHeight = 290;
            Window.Height = Clamp(board.DetailHeight ?? Math.Max(378, homeHeight), Window.MinHeight, Window.MaxHeight);
            FitAndRemember(false);
            Window.UpdateLayout();
            notes.Focus();
            notes.ScrollToHome();
            UpdateJumpButton();
        }

        private void GoToEnd()
        {
            notes.Focus();
            notes.CaretIndex = notes.Text.Length;
            notes.ScrollToEnd();
        }

        private void NoteHints()
        {
            Get<TextBlock>("TitleHint").Visibility = Visible(noteTitle.Text.Length == 0);
            Get<TextBlock>("NotesHint").Visibility = Visible(notes.Text.Length == 0);
        }

        private void UpdateJumpButton()
        {
            ButtonFor("Append").Visibility = Visible(notes.ExtentHeight > notes.ViewportHeight + 1);
        }

        private void NoteChanged(object sender, TextChangedEventArgs args)
        {
            if (current == null) return;
            NoteHints();
            saveStatus.Text = "正在保存…";
            noteTimer.Stop();
            noteTimer.Start();
        }

        private bool SaveNote()
        {
            bool pending = noteTimer.IsEnabled;
            noteTimer.Stop();
            if (current == null || (!pending && !dirty)) return true;
            string title = Board.Normalize(noteTitle.Text);
            if (title.Length > 0) current.Text = title;
            current.Notes = notes.Text;
            bool saved = Persist();
            saveStatus.Text = !saved ? "保存失败" : (title.Length == 0 ? "保留原标题" : "已保存");
            return saved;
        }

        private void GoBack()
        {
            if (current == null || !SaveNote()) return;
            current = null;
            Get<Grid>("Details").Visibility = Visibility.Collapsed;
            Get<Grid>("Page").Visibility = Visibility.Visible;
            Window.MinHeight = 154;
            Window.Height = homeHeight;
            Window.Top = homeTop;
            Window.Left = homeLeft;
            Render();
            Window.UpdateLayout();
            scroller.ScrollToVerticalOffset(listOffset);
        }
    }
}
