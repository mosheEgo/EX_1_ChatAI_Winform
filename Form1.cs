using System.Drawing.Drawing2D;

namespace EX_1_ChatAI_Winform
{
    public partial class Form1 : Form
    {
        private enum Speaker
        {
            User = 1,
            Ai = 2
        }

        private static class Palette
        {
            public static readonly Color AppBg = Color.FromArgb(238, 243, 248);
            public static readonly Color Card = Color.FromArgb(255, 255, 255);
            public static readonly Color InputBg = Color.FromArgb(255, 255, 255);
            public static readonly Color ChatBg = Color.FromArgb(246, 248, 251);
            public static readonly Color BorderPrimary = Color.FromArgb(136, 151, 170);
            public static readonly Color BorderInner = Color.FromArgb(191, 201, 214);

            public static readonly Color TextStrong = Color.FromArgb(31, 42, 55);
            public static readonly Color TextSoft = Color.FromArgb(82, 96, 109);

            public static readonly Color SoftSecondary = Color.FromArgb(231, 237, 244);
            public static readonly Color HeaderText = Color.FromArgb(74, 90, 106);

            public static readonly Color SendBg = Color.FromArgb(95, 143, 184);
            public static readonly Color SendHover = Color.FromArgb(79, 126, 167);

            public static readonly Color ClearBtnBack = Color.FromArgb(248, 250, 252);
            public static readonly Color ClearBtnBorder = Color.FromArgb(138, 151, 166);
            public static readonly Color ClearBtnText = Color.FromArgb(74, 85, 99);

            public static readonly Color SecondaryFill = Color.FromArgb(231, 237, 244);

            // Chat bubbles: colors only (geometry unchanged)
            public static readonly Color UserBubble = Color.FromArgb(199, 230, 225);
            public static readonly Color AiBubble = Color.FromArgb(221, 227, 242);
            public static readonly Color ErrorBubble = Color.FromArgb(253, 236, 236);
        }

        private enum ProviderKind
        {
            OpenAI = 1,
            Gemini = 2
        }

        private sealed record ModelChoice(string DisplayName, ProviderKind Provider, string ModelId)
        {
            public override string ToString() => DisplayName;
        }

        private Gemini_SDK? _gemini;
        private OpenAI_SDK_Response? _openAi;

        private readonly List<Control> _messageRows = new();
        private readonly Dictionary<Control, Speaker> _rowSpeakers = new();
        private Panel? _userDraftRow;
        private SpeechBubble? _userDraftBubble;
        private ThinkingDots? _userDraftDots;

        private Panel? _aiThinkingRow;
        private SpeechBubble? _aiThinkingBubble;
        private ThinkingDots? _aiThinkingDots;
        private int _contentScrollHeight;
        private int _scrollY;
        private bool _hadOverflow;
        private readonly Panel _chatHost = new();
        private IMessageFilter? _wheelFilter;

        private const int ChatBottomPaddingPx = 40;
        private const int BubbleTailOffsetMultiline = 14;
        private const int BubbleTailOffsetSingleLine = 9;

        private static readonly ModelChoice[] _modelOptions =
        [
            new ModelChoice("OpenAI — gpt-5-mini", ProviderKind.OpenAI, "gpt-5-mini"),
            new ModelChoice("OpenAI — gpt-4-mini", ProviderKind.OpenAI, "gpt-4-mini"),
            new ModelChoice("Gemini — gemini-3", ProviderKind.Gemini, "gemini-3"),
            new ModelChoice("Gemini — gemini-2.5", ProviderKind.Gemini, "gemini-2.5-flash")
        ];

        private ModelChoice? _selectedModel;

        private RoundedPanel? _hdrModel;
        private RoundedPanel? _hdrSystem;
        private TableLayoutPanel? _tlpModelInner;
        private TableLayoutPanel? _tlpSpInner;
        private Panel? _selectedModelRowPanel;

        public Form1()
        {
            InitializeComponent();


            BuildEmbeddedTopHeaders();

            Font = new Font("Segoe UI", 10.5F);
            BackColor = Palette.AppBg;
            EnableDoubleBuffer(this);

            // Manual scroll: no AutoScroll / no system scrollbars (avoids flicker + scrollbar fights).
            pnlChatScroll.AutoScroll = false;
            _chatHost.AutoScroll = false;
            _chatHost.TabStop = false;
            pnlChatScroll.Controls.Add(_chatHost);
            _chatHost.SendToBack();
            pnlAiOverlay.BringToFront();

            ApplyModernTheme();
            WireRoundedChrome();
            EnableDoubleBuffer(pnlChatScroll);
            EnableDoubleBuffer(_chatHost);

            // Keep WhatsApp-style chat area without split headers.
            lblUserHeader.Visible = false;
            lblAiHeader.Visible = false;
            if (tlpChat.RowStyles.Count > 0)
            {
                tlpChat.RowStyles[0].Height = 0;
                tlpChat.RowStyles[0].SizeType = SizeType.Absolute;
            }

            pnlChatScroll.Resize += (_, _) =>
            {
                UpdateBubbleMaxWidths();
                LayoutMessages();
            };

            _wheelFilter = new ChatWheelFilter(this);
            Application.AddMessageFilter(_wheelFilter);
            FormClosing += (_, _) =>
            {
                if (_wheelFilter is not null)
                {
                    Application.RemoveMessageFilter(_wheelFilter);
                    _wheelFilter = null;
                }
            };

            btnSend.Click += async (_, _) => await SendAsync();
            btnClear.Click += (_, _) => ClearAll();

            txtUserInput.TextChanged += (_, _) => HandleTyping();
            txtUserInput.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    await SendAsync();
                }
            };

            LoadModels();
        }

        private void HandleTyping()
        {
            var text = txtUserInput.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                RemoveUserDraft();
                return;
            }

            if (_userDraftRow != null) return;

            // Show a thinking bubble for the user while typing
            (_userDraftRow, _userDraftBubble, _userDraftDots) = AddThinkingBubble(Speaker.User);
        }

        private void RemoveUserDraft()
        {
            if (_userDraftRow == null) return;
            _chatHost.Controls.Remove(_userDraftRow);
            _messageRows.Remove(_userDraftRow);
            _rowSpeakers.Remove(_userDraftRow);
            _userDraftRow.Dispose();
            _userDraftRow = null;
            _userDraftBubble = null;
            _userDraftDots = null;
            LayoutMessages();
        }

        private static RoundedPanel CreateTextOnlyHeaderPill(string hebrewText)
        {
            var font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold);
            var textSize = TextRenderer.MeasureText(hebrewText, font);
            var pill = new RoundedPanel
            {
                CornerRadius = 10,
                BorderThickness = 1,
                Padding = new Padding(12, 5, 12, 5),
                Margin = new Padding(0),
                Size = new Size(textSize.Width + 26, textSize.Height + 12),
                RightToLeft = RightToLeft.No   // prevent RTL inheritance from form mirroring label Dock
            };
            var lbl = new Label
            {
                Dock = DockStyle.Fill,
                Text = hebrewText,
                Font = font,
                TextAlign = ContentAlignment.MiddleRight,
                RightToLeft = RightToLeft.No,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            pill.Controls.Add(lbl);
            return pill;
        }

        private static void StyleHeaderPill(RoundedPanel? pill)
        {
            if (pill == null || pill.Controls.Count == 0)
            {
                return;
            }

            pill.BackColor = Palette.SoftSecondary;
            pill.BorderColor = Palette.BorderInner;
            if (pill.Controls[0] is Label l)
            {
                l.ForeColor = Palette.HeaderText;
                l.BackColor = Palette.SoftSecondary;
            }
        }


        private void BuildEmbeddedTopHeaders()
        {
            pnlTopCardRight.Controls.Clear();
            pnlTopCardLeft.Controls.Clear();

            _tlpModelInner = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 0, 8, 8),
                BackColor = Color.White,
                Margin = new Padding(0)
            };
            var tlpModel = _tlpModelInner;
            tlpModel.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            tlpModel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var hostModel = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 54,
                BackColor = Color.White,
                Padding = new Padding(8, 6, 8, 6)
            };
            _hdrModel = CreateTextOnlyHeaderPill("מודלים");
            hostModel.Controls.Add(_hdrModel);
            hostModel.Layout += (_, _) =>
            {
                if (_hdrModel == null) return;
                _hdrModel.Left = Math.Max(0, hostModel.ClientSize.Width - hostModel.Padding.Right - _hdrModel.Width);
                _hdrModel.Top = Math.Max(0, (hostModel.ClientSize.Height - _hdrModel.Height) / 2);
            };

            var pnlModelsListShell = new Panel
            {
                Dock = DockStyle.Top,
                Height = _modelOptions.Length * 40 + 12,
                BackColor = Color.White,
                Padding = new Padding(5),
                Margin = new Padding(8, 12, 8, 8),
                BorderStyle = BorderStyle.FixedSingle,
            };

            for (var i = _modelOptions.Length - 1; i >= 0; i--)
            {
                var capturedChoice = _modelOptions[i];
                var isDefault = (i == 0);
                var row = new Panel
                {
                    Height = 40,
                    Dock = DockStyle.Top,
                    BackColor = isDefault ? Palette.SoftSecondary : Color.White,
                    Cursor = Cursors.Hand,
                    Padding = new Padding(10, 0, 10, 0)
                };
                if (isDefault)
                    _selectedModelRowPanel = row;

                var rowLbl = new Label
                {
                    Text = capturedChoice.DisplayName,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    RightToLeft = RightToLeft.No,
                    AutoEllipsis = true,
                    Cursor = Cursors.Hand,
                    ForeColor = Palette.TextStrong,
                    BackColor = Color.Transparent
                };
                row.Controls.Add(rowLbl);

                var capturedRow = row;
                capturedRow.Click += (_, _) =>
                {
                    _selectedModel = capturedChoice;
                    if (_selectedModelRowPanel != null)
                        _selectedModelRowPanel.BackColor = Color.White;
                    _selectedModelRowPanel = capturedRow;
                    capturedRow.BackColor = Palette.SoftSecondary;
                    RecreateClientAndClearHistory();
                };
                rowLbl.Click += (_, _) =>
                {
                    _selectedModel = capturedChoice;
                    if (_selectedModelRowPanel != null)
                        _selectedModelRowPanel.BackColor = Color.White;
                    _selectedModelRowPanel = capturedRow;
                    capturedRow.BackColor = Palette.SoftSecondary;
                    RecreateClientAndClearHistory();
                };
                capturedRow.MouseEnter += (_, _) => { if (capturedRow != _selectedModelRowPanel) capturedRow.BackColor = Color.FromArgb(245, 247, 251); };
                capturedRow.MouseLeave += (_, _) => { if (capturedRow != _selectedModelRowPanel) capturedRow.BackColor = Color.White; };
                rowLbl.MouseEnter += (_, _) => { if (capturedRow != _selectedModelRowPanel) capturedRow.BackColor = Color.FromArgb(245, 247, 251); };
                rowLbl.MouseLeave += (_, _) => { if (capturedRow != _selectedModelRowPanel) capturedRow.BackColor = Color.White; };

                pnlModelsListShell.Controls.Add(capturedRow);
            }

            tlpModel.Controls.Add(hostModel, 0, 0);
            tlpModel.Controls.Add(pnlModelsListShell, 0, 1);
            pnlTopCardRight.Controls.Add(tlpModel);

            _tlpSpInner = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 0, 8, 8),
                BackColor = Color.White,
                Margin = new Padding(0)
            };
            var tlpSp = _tlpSpInner;
            tlpSp.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            tlpSp.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var hostSp = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 54,
                BackColor = Color.White,
                Padding = new Padding(8, 6, 8, 6)
            };
            _hdrSystem = CreateTextOnlyHeaderPill("הנחיות מערכת");
            hostSp.Controls.Add(_hdrSystem);
            hostSp.Layout += (_, _) =>
            {
                if (_hdrSystem == null) return;
                _hdrSystem.Left = Math.Max(0, hostSp.ClientSize.Width - hostSp.Padding.Right - _hdrSystem.Width);
                _hdrSystem.Top = Math.Max(0, (hostSp.ClientSize.Height - _hdrSystem.Height) / 2);
            };

            var pnlSystemPromptShell = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(8),
                Margin = new Padding(8, 12, 8, 8),
                BorderStyle = BorderStyle.FixedSingle,
            };
            txtSystemPrompt.Dock = DockStyle.Fill;
            pnlSystemPromptShell.Controls.Add(txtSystemPrompt);

            tlpSp.Controls.Add(hostSp, 0, 0);
            tlpSp.Controls.Add(pnlSystemPromptShell, 0, 1);
            pnlTopCardLeft.Controls.Add(tlpSp);

            hostModel.PerformLayout();
            hostSp.PerformLayout();
        }


        private void ApplyModernTheme()
        {
            tlpRoot.BackColor = Palette.AppBg;
            tlpTop.BackColor = Palette.AppBg;

            pnlBottomCard.BackColor = Color.FromArgb(114, 128, 145);
            tlpBottom.BackColor = Palette.Card;

            _tlpModelInner!.BackColor = Color.White;
            _tlpSpInner!.BackColor = Color.White;
            if (_tlpModelInner.GetControlFromPosition(0, 0) is Panel hModelHost)
            {
                hModelHost.BackColor = Color.White;
            }

            if (_tlpSpInner.GetControlFromPosition(0, 0) is Panel hSysHost)
            {
                hSysHost.BackColor = Color.White;
            }

            StyleHeaderPill(_hdrModel);
            StyleHeaderPill(_hdrSystem);

            txtSystemPrompt.BackColor = Color.White;
            txtSystemPrompt.ForeColor = Palette.TextStrong;

            // BackColor-as-border: the card's gray background shows as a 2px rim
            // around the white inner TLP. No drawing code needed → no paint-loop.
            pnlTopCardRight.BackColor = Color.FromArgb(114, 128, 145);
            pnlTopCardRight.Padding = new Padding(2);
            pnlTopCardLeft.BackColor = Color.FromArgb(114, 128, 145);
            pnlTopCardLeft.Padding = new Padding(2);
            pnlUserInputShell.BackColor = Color.White;

            // Chat: same BackColor-as-border approach
            pnlChatContainer.BackColor = Color.FromArgb(114, 128, 145);
            pnlChatContainer.Padding = new Padding(2);
            tlpChat.BackColor = Palette.ChatBg;
            pnlChatScroll.BackColor = Palette.ChatBg;
            _chatHost.BackColor = Palette.ChatBg;

            lblUserHeader.BackColor = Palette.ChatBg;
            lblAiHeader.BackColor = Palette.ChatBg;
            lblUserHeader.ForeColor = Palette.TextStrong;
            lblAiHeader.ForeColor = Palette.TextStrong;

            txtUserInput.BackColor = Color.White;
            txtUserInput.ForeColor = Palette.TextStrong;

            StylePrimaryButton(btnSend);
            StyleSecondaryButton(btnClear);
        }

        private void WireRoundedChrome()
        {
            btnSend.MouseEnter += (_, _) =>
            {
                if (btnSend.Enabled)
                    btnSend.BackColor = Color.FromArgb(57, 103, 148);
            };
            btnSend.MouseLeave += (_, _) =>
            {
                btnSend.BackColor = Color.FromArgb(72, 118, 162);
            };

            btnClear.MouseEnter += (_, _) =>
            {
                if (btnClear.Enabled)
                    btnClear.BackColor = Color.FromArgb(210, 220, 232);
            };
            btnClear.MouseLeave += (_, _) =>
            {
                btnClear.BackColor = Color.FromArgb(231, 237, 244);
            };
        }

        private static void ApplyRoundedRegion(Control control, int radius)
        {
            void update()
            {
                if (control.Width <= 1 || control.Height <= 1)
                {
                    return;
                }

                var rect = control.ClientRectangle;
                rect.Width -= 1;
                rect.Height -= 1;
                using var path = CreateRoundRectPath(rect, radius);
                control.Region = new Region(path);
            }

            control.SizeChanged += (_, _) => update();
            update();
        }

        private static GraphicsPath CreateRoundRectPath(Rectangle rect, int radius)
        {
            var r = Math.Max(0, radius);
            var d = r * 2;
            var path = new GraphicsPath();
            if (r == 0)
            {
                path.AddRectangle(rect);
                path.CloseFigure();
                return path;
            }

            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void StylePrimaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = Color.FromArgb(72, 118, 162);
            btn.ForeColor = Color.White;
            btn.Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            btn.TextAlign = ContentAlignment.MiddleCenter;
        }

        private void StyleSecondaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = Color.FromArgb(114, 128, 145);
            btn.BackColor = Color.FromArgb(231, 237, 244);
            btn.ForeColor = Color.FromArgb(44, 58, 74);
            btn.Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            btn.TextAlign = ContentAlignment.MiddleCenter;
        }

        private void LoadModels()
        {
            _selectedModel = _modelOptions[0];
        }

        private ModelChoice? SelectedModel => _selectedModel;

        private void RecreateClientAndClearHistory()
        {
            _gemini = null;
            _openAi = null;
            ClearAll();
        }

        private void ClearAll()
        {
            _chatHost.SuspendLayout();
            for (var i = _chatHost.Controls.Count - 1; i >= 0; i--)
            {
                var c = _chatHost.Controls[i];
                _chatHost.Controls.RemoveAt(i);
                c.Dispose();
            }
            _chatHost.ResumeLayout(false);
            _messageRows.Clear();
            _rowSpeakers.Clear();
            _userDraftRow = null;
            _userDraftBubble = null;
            _userDraftDots = null;
            _aiThinkingRow = null;
            _aiThinkingBubble = null;
            _aiThinkingDots = null;
            _contentScrollHeight = 0;
            _scrollY = 0;
            _hadOverflow = false;
            LayoutMessages();
            _gemini?.ClearHistory();
            _openAi?.ClearHistory();
        }

        private async Task SendAsync()
        {
            var model = SelectedModel;
            if (model is null) return;

            var userText = (txtUserInput.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(userText)) return;

            var systemPrompt = (txtSystemPrompt.Text ?? string.Empty).Trim();

            // Finalize user's draft bubble (created while typing)
            Panel userRow;
            SpeechBubble userBubble;
            if (_userDraftRow != null && _userDraftBubble != null)
            {
                userRow = _userDraftRow;
                userBubble = _userDraftBubble;
                SetBubbleContentToText(userBubble, userText);
                _userDraftDots?.Dispose();
                _userDraftDots = null;
                _userDraftRow = null;
                _userDraftBubble = null;
                // Draft row is already in collection; keep only one instance.
            }
            else
            {
                (userRow, userBubble) = AddTextBubble(Speaker.User, userText);
            }

            // AI thinking bubble appears immediately after user sends
            (_aiThinkingRow, _aiThinkingBubble, _aiThinkingDots) = AddThinkingBubble(Speaker.Ai);
            txtUserInput.Clear();

            SetUiBusy(true);

            try
            {
                // Full response only when the model finishes (no streaming chunks in the UI).
                var answer = await CallModelAsync(model, systemPrompt, userText);
                if (_aiThinkingBubble != null)
                {
                    SetBubbleContentToText(_aiThinkingBubble, answer, requestLayout: true);
                }
            }
            catch (Exception ex)
            {
                if (_aiThinkingBubble != null)
                {
                    SetBubbleContentToText(_aiThinkingBubble, ex.Message, isError: true, requestLayout: true);
                }
            }
            finally
            {
                _aiThinkingDots?.Dispose();
                _aiThinkingDots = null;
                _aiThinkingRow = null;
                _aiThinkingBubble = null;
                SetUiBusy(false);
            }
        }

        private async Task<string> CallModelAsync(ModelChoice model, string systemPrompt, string userText)
        {
            switch (model.Provider)
            {
                case ProviderKind.OpenAI:
                    _openAi ??= new OpenAI_SDK_Response(model.ModelId, string.IsNullOrWhiteSpace(systemPrompt) ? null : systemPrompt);
                    return await _openAi.Call(userText);

                case ProviderKind.Gemini:
                    _gemini ??= new Gemini_SDK(model.ModelId, string.IsNullOrWhiteSpace(systemPrompt) ? null : systemPrompt);
                    return await _gemini.Call(userText);

                default:
                    throw new NotSupportedException("Unsupported model provider.");
            }
        }

        private (Panel Row, SpeechBubble Bubble) AddTextBubble(Speaker speaker, string text)
        {
            var row = new Panel
            {
                AutoSize = false,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Palette.ChatBg,
                Width = GetChatViewportWidth()
            };

            var bubble = CreateBubble(speaker, isThinking: false, isError: false);

            bubble.Dock = speaker == Speaker.User ? DockStyle.Left : DockStyle.Right;
            bubble.Margin = speaker == Speaker.User
                ? new Padding(36, 3, 50, 3)
                : new Padding(50, 3, 24, 3);

            row.Controls.Add(bubble);
            _chatHost.Controls.Add(row);
            _messageRows.Add(row);
            _rowSpeakers[row] = speaker;
            // Measure after the row is parented so viewport width / max-text limits match real layout (fixes first bubble width).
            SetBubbleContentToText(bubble, text);
            LayoutMessages();
            ScrollToBottomForce();
            return (row, bubble);
        }

        private (Panel Row, SpeechBubble Bubble, ThinkingDots Dots) AddThinkingBubble(Speaker speaker)
        {
            var row = new Panel
            {
                AutoSize = false,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Palette.ChatBg,
                Width = GetChatViewportWidth()
            };

            var bubble = CreateBubble(speaker, isThinking: true, isError: false);
            bubble.Dock = speaker == Speaker.User ? DockStyle.Left : DockStyle.Right;
            bubble.Margin = speaker == Speaker.User
                ? new Padding(36, 3, 50, 3)
                : new Padding(50, 3, 24, 3);

            var dots = new ThinkingDots
            {
                DotDiameter = 6,
                DotSpacing = 7,
                DotColor = Palette.TextSoft,
                BackColor = bubble.FillColor,
                Margin = new Padding(0),
                Anchor = AnchorStyles.None
            };

            bubble.StretchContent = false;
            bubble.Content = dots;

            row.Controls.Add(bubble);
            _chatHost.Controls.Add(row);
            _messageRows.Add(row);
            _rowSpeakers[row] = speaker;
            LayoutMessages();
            ScrollToBottomForce();
            return (row, bubble, dots);
        }

        private SpeechBubble CreateBubble(Speaker speaker, bool isThinking, bool isError)
        {
            var bubble = new SpeechBubble
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(14, 12, 14, 12),
                BackColor = Palette.ChatBg,
                FillColor = isError
                    ? Palette.ErrorBubble
                    : speaker == Speaker.User ? Palette.UserBubble : Palette.AiBubble,
                BorderColor = Palette.BorderInner,
                BorderThickness = 1,
                CornerRadius = 18,
                TailSide = speaker == Speaker.User ? BubbleTailSide.Left : BubbleTailSide.Right,
                TailOffsetY = 14,
                TailWidth = 12,
                TailHeight = 10,
                MaximumSize = new Size(GetBubbleMaxWidth(), 0),
                RightToLeft = RightToLeft.Yes
            };

            if (isThinking)
            {
                // Keep it compact (WhatsApp-like)
                // Same baseline one-line height as text bubbles
                bubble.Padding = new Padding(11, 5, 11, 5);
                bubble.MinimumSize = new Size(56, 30);
                bubble.TailHeight = 8;
                bubble.TailOffsetY = BubbleTailOffsetSingleLine;
            }

            return bubble;
        }

        private void SetBubbleContentToText(
            SpeechBubble bubble,
            string text,
            bool isError = false,
            bool requestLayout = true)
        {
            bubble.StretchContent = true;
            // Normalize geometry when turning thinking bubble into text bubble
            bubble.Padding = new Padding(11, 5, 11, 5);
            bubble.MinimumSize = new Size(56, 30);
            bubble.TailHeight = 10;
            var max = GetBubbleMaxWidth() - bubble.Padding.Horizontal - bubble.TailWidth;
            var content = text ?? string.Empty;

            BubbleTextView txt;
            if (bubble.Content is BubbleTextView existing)
            {
                txt = existing;
            }
            else
            {
                txt = new BubbleTextView();
                bubble.Content = txt;
            }

            txt.BubbleText = content;
            txt.MaxTextWidth = max;
            txt.ForeColor = isError ? Color.FromArgb(140, 44, 44) : Palette.TextStrong;
            txt.BackColor = isError ? Palette.ErrorBubble : bubble.FillColor;
            var sizeChanged = txt.RecalculateSize();

            bubble.TailOffsetY = txt.IsSingleLine ? BubbleTailOffsetSingleLine : BubbleTailOffsetMultiline;
            bubble.Invalidate();

            bubble.FillColor = isError ? Palette.ErrorBubble : bubble.FillColor;

            var shouldLayout = requestLayout || sizeChanged;
            if (shouldLayout)
            {
                LayoutMessages();
                ScrollToBottomForce();
            }
        }

        private void ScrollToBottomForce()
        {
            if (pnlChatScroll.ClientSize.Height <= 0)
            {
                return;
            }

            _scrollY = GetMaxScrollY();
            ApplyChatHostLayout();
        }

        private int GetMaxScrollY()
        {
            var viewH = pnlChatScroll.ClientSize.Height;
            if (viewH <= 0)
            {
                return 0;
            }

            return Math.Max(0, _contentScrollHeight - viewH);
        }

        private void ResetScrollToTop()
        {
            _scrollY = 0;
            ApplyChatHostLayout();
        }

        private void ApplyChatHostLayout()
        {
            if (pnlChatScroll.ClientSize.Height <= 0)
            {
                return;
            }

            _scrollY = Math.Max(0, Math.Min(GetMaxScrollY(), _scrollY));
            _chatHost.Location = new Point(0, -_scrollY);
        }

        private bool HandleChatWheel(ref Message m)
        {
            if (!pnlChatScroll.IsHandleCreated || !pnlChatScroll.Visible)
            {
                return false;
            }

            if (pnlChatScroll.ClientSize.Height <= 0)
            {
                return false;
            }

            if (!pnlChatScroll.RectangleToScreen(pnlChatScroll.ClientRectangle).Contains(Control.MousePosition))
            {
                return false;
            }

            var delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            var lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0)
            {
                lines = 3;
            }

            var px = (int)Math.Round(-delta / 120.0 * lines * 18.0);
            var maxY = GetMaxScrollY();
            _scrollY = Math.Max(0, Math.Min(maxY, _scrollY + px));
            ApplyChatHostLayout();

            return true;
        }

        private void UpdateBubbleMaxWidths()
        {
            // Update text wrapping on resize
            var bubbleMax = GetBubbleMaxWidth();

            foreach (Control row in _messageRows)
            {
                if (row is not Panel p || p.Controls.Count == 0) continue;
                if (p.Controls[0] is not SpeechBubble bubble) continue;

                bubble.MaximumSize = new Size(bubbleMax, 0);
                if (bubble.Content is BubbleTextView txt)
                {
                    txt.MaxTextWidth = bubbleMax - bubble.Padding.Horizontal - bubble.TailWidth;
                    txt.RecalculateSize();
                }
            }

            LayoutMessages();
        }

        private void LayoutMessages()
        {
            var y = 10;
            var w = GetChatViewportWidth();
            Speaker? prevSpeaker = null;

            _chatHost.SuspendLayout();
            foreach (var row in _messageRows)
            {
                var speaker = _rowSpeakers.TryGetValue(row, out var s) ? s : (Speaker?)null;
                var verticalGap = prevSpeaker == null ? 10 : (prevSpeaker == speaker ? 10 : 20);
                y += verticalGap;

                row.Width = w;
                row.Left = 0;
                row.Top = y;

                if (row is Panel p && p.Controls.Count > 0 && p.Controls[0] is SpeechBubble bubble)
                {
                    var pref = bubble.GetPreferredSize(new Size(w, int.MaxValue));
                    // Guard against pathological MeasureText heights that explode scroll range and "empty" the chat.
                    const int maxBubblePrefHeight = 32000;
                    if (pref.Height > maxBubblePrefHeight)
                    {
                        pref.Height = maxBubblePrefHeight;
                    }

                    var lineH = Font.Height + bubble.Padding.Vertical;
                    var oneLine = pref.Height <= lineH + 4;
                    var extra = oneLine ? 0 : 2;
                    var thinkingPad = bubble.Content is ThinkingDots ? 8 : 0;
                    row.Height = pref.Height + bubble.Margin.Vertical + extra + thinkingPad;
                }
                else
                {
                    row.Height = Math.Max(56, row.PreferredSize.Height);
                }

                y += row.Height;
                prevSpeaker = speaker;
            }
            _contentScrollHeight = Math.Max(0, y + ChatBottomPaddingPx);
            _chatHost.Width = w;
            _chatHost.Height = Math.Max(1, _contentScrollHeight);
            _chatHost.ResumeLayout(false);
            _scrollY = Math.Min(_scrollY, GetMaxScrollY());
            ApplyChatHostLayout();

            // Insight (keep for future): first time content exceeds the viewport, WinForms/manual host
            // layout can paint one frame with stale client/child bounds — looks like clipped/distorted
            // bubble edges. A deferred settle pass after that transition removes the glitch; later
            // frames are stable so we only do this once per overflow session (_hadOverflow).
            var viewH = pnlChatScroll.ClientSize.Height;
            var hasOverflowNow = viewH > 0 && _contentScrollHeight > viewH;
            if (!_hadOverflow && hasOverflowNow && IsHandleCreated)
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (pnlChatScroll.ClientSize.Height <= 0)
                    {
                        return;
                    }

                    _scrollY = Math.Min(_scrollY, GetMaxScrollY());
                    ApplyChatHostLayout();
                    _chatHost.Invalidate();
                }));
            }
            _hadOverflow = hasOverflowNow;
        }

        private int GetBubbleMaxWidth()
        {
            // Keep bubbles around 60% of chat width for cleaner proportions.
            var byRatio = (int)Math.Round(GetChatViewportWidth() * 0.60);
            return Math.Max(280, byRatio);
        }

        private int GetChatViewportWidth()
        {
            var cw = pnlChatScroll.ClientSize.Width;
            if (cw <= 0)
            {
                cw = pnlChatScroll.DisplayRectangle.Width;
            }

            if (cw <= 0)
            {
                cw = Math.Max(1, pnlChatContainer.ClientSize.Width - pnlChatContainer.Padding.Horizontal - 28);
            }

            if (cw <= 0)
            {
                cw = 600;
            }

            return Math.Max(200, cw - 8);
        }

        private void SetUiBusy(bool busy)
        {
            btnSend.Enabled = !busy;
            btnClear.Enabled = !busy;
            txtSystemPrompt.ReadOnly = busy;
            txtUserInput.ReadOnly = busy;
        }

        private sealed class ChatWheelFilter : IMessageFilter
        {
            private readonly Form1 _form;

            public ChatWheelFilter(Form1 form) => _form = form;

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x020A)
                {
                    return false;
                }

                return _form.HandleChatWheel(ref m);
            }
        }

        private static void EnableDoubleBuffer(Control control)
        {
            var prop = typeof(Control).GetProperty(
                "DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
            );
            prop?.SetValue(control, true);
        }
    }
}
