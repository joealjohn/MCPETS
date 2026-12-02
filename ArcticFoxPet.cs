using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ArcticFoxDesktopPet
{
    internal enum PetMode
    {
        Idle,
        Walk,
        Run,
        Sit,
        Sleep,
        Stretch,
        Play,
        Chase,
        Crouch,
        Pounce,
        Land,
        Focus,
        Drop,
        Jump,
        Curious,
        Petted,
        Dragged,
        Annoyed,
        BerryTreat,
        BerryHop
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct RawDevice
        {
            public ushort Page;
            public ushort Usage;
            public uint Flags;
            public IntPtr Window;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static extern bool RegisterRawInputDevices(ref RawDevice device, uint count, uint size);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct ScreenPoint
        {
            public int X, Y;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct WindowRect
        {
            public int Left, Top, Right, Bottom;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct GuiThreadInfo
        {
            public uint Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public WindowRect CaretRect;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr window, out WindowRect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr window, ref ScreenPoint point);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct LastInputInfo
        {
            public uint Size, Tick;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetLastInputInfo(ref LastInputInfo info);

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    }

    internal sealed class FoxPetApplication : Application
    {
        private const uint IdleNapMilliseconds = 30000;
        private const double PetSize = 146.0;
        private const double SpriteGround = 201.0 / 222.0;
        private MenuItem typingItem;
        private readonly Random random = new Random();
        private Mutex instanceMutex;
        private Window petWindow;
        private Grid petCanvas;
        private FoxModel fox;
        private Vector workEyeTarget;
        private Vector pointerEyeTarget;
        private Vector currentEyeOffset;
        private double typingNod;
        private double typingNodVelocity;
        private TextBlock reactionText;
        private readonly TextBlock[] sleepLetters = new TextBlock[3];
        private uint? sleepInputTick;
        private Image berryImage;
        private TranslateTransform berryTransform;
        private RotateTransform petTilt;
        private ScaleTransform currentFlip;
        private TranslateTransform spriteLift;
        private double turnProgress = -1.0;
        private double stride;
        private double dragLean;
        private DateTime modeStartedAt;
        private double pounceSpeed;
        private bool typingReactions = true;
        private IntPtr inputBuffer;
        private bool rawInputRegistered;
        private HwndSource inputSource;
        private DateTime lastTap;
        private double tapInterval;
        private DateTime nextWorkTargetAt;
        private DateTime nextWorkFaceAt;
        private DateTime workSquintUntil;
        private double workLookUp;
        private int workReactionCount;
        private bool workPauseShown;
        private double typingEnergy;
        private int tapSide = -1;
        private int clickCount;
        private bool annoyedDrop;
        private DispatcherTimer timer;
        private MenuItem pauseItem;
        private MenuItem chaseItem;
        private DateTime lastTick;
        private DateTime modeEndsAt;
        private DateTime lastAutomaticChase = DateTime.MinValue;
        private PetMode mode = PetMode.Idle;
        private double x;
        private double y;
        private double velocityX;
        private double velocityY;
        private double targetX;
        private int direction = -1;
        private bool paused;
        private bool chaseEnabled = true;
        private bool stayHere;
        private DateTime hoverSince = DateTime.MinValue;
        private bool hoverAcknowledged;
        private bool shuttingDown;
        private bool dragCandidate;
        private bool isDragging;
        private Point dragOffset;
        private Point dragStartScreen;
        private DateTime dragStartedAt;
        private double dragDistance;
        private System.Drawing.Point cursorMotionAnchor;
        private System.Drawing.Point lastChasePointer;
        private DateTime lastPointerMotion = DateTime.MinValue;
        private double crouchTarget;
        private double cursorDistance;
        private bool cursorInChaseRange;
        private bool cursorNearFloor;
        private Rect workArea;

        [STAThread]
        public static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs args)
            {
                Log("Unhandled exception: " + args.ExceptionObject);
            };

            try
            {
                Log("Starting MC Arctic Fox Desktop Pet.");
                FoxPetApplication app = new FoxPetApplication();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run();
                Log("Application event loop ended.");
            }
            catch (Exception ex)
            {
                Log("Fatal startup exception: " + ex);
            }
        }

        private static void Log(string message)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ArcticFoxPet.log"),
                    DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
            }
            catch { }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool isFirstInstance;
            instanceMutex = new Mutex(true, "Local\\MCArcticFoxDesktopPet_Deluxe_2026_12", out isFirstInstance);
            if (!isFirstInstance)
            {
                Shutdown();
                return;
            }

            try
            {
                Log("Building transparent pet window.");
                BuildWindow();
                PlaceInitially();
                BeginMode(PetMode.Idle, 2.2);
                RenderPet(DateTime.UtcNow);
                Log("Articulated 3D arctic fox is running.");
                petWindow.Show();
                StartTimer();
                Log("Pet window is running.");
            }
            catch (Exception ex)
            {
                Log("OnStartup failure: " + ex);
                MessageBox.Show(
                    "The arctic fox could not start.\n\n" + ex.Message,
                    "Arctic Fox Desktop Pet",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown();
            }
        }

        private void BuildWindow()
        {
            petWindow = new Window();
            petWindow.Title = "MC Arctic Fox Desktop Pet";
            petWindow.Width = PetSize;
            petWindow.Height = PetSize;
            petWindow.WindowStyle = WindowStyle.None;
            petWindow.ResizeMode = ResizeMode.NoResize;
            petWindow.AllowsTransparency = true;
            petWindow.Background = Brushes.Transparent;
            petWindow.Topmost = true;
            petWindow.ShowInTaskbar = false;
            petWindow.ShowActivated = false;
            petWindow.Focusable = false;
            petWindow.SizeToContent = SizeToContent.Manual;
            petWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            petWindow.SnapsToDevicePixels = true;

            petCanvas = new Grid();
            petCanvas.Background = Brushes.Transparent;
            petCanvas.Cursor = Cursors.Hand;
            petTilt = new RotateTransform(0.0);

            currentFlip = new ScaleTransform(1.0, 1.0);
            fox = new FoxModel();
            spriteLift = new TranslateTransform();
            TransformGroup motion = new TransformGroup();
            motion.Children.Add(currentFlip);
            motion.Children.Add(petTilt);
            motion.Children.Add(spriteLift);
            fox.View.RenderTransformOrigin = new Point(0.5, SpriteGround);
            fox.View.RenderTransform = motion;
            petCanvas.Children.Add(fox.View);

            reactionText = new TextBlock();
            reactionText.FontSize = 31.0;
            reactionText.FontFamily = new FontFamily("Segoe UI Symbol");
            reactionText.Foreground = new SolidColorBrush(Color.FromRgb(238, 92, 116));
            reactionText.HorizontalAlignment = HorizontalAlignment.Center;
            reactionText.VerticalAlignment = VerticalAlignment.Top;
            reactionText.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
            reactionText.Opacity = 0.0;
            reactionText.IsHitTestVisible = false;
            reactionText.Effect = new DropShadowEffect
            {
                BlurRadius = 3.0,
                ShadowDepth = 1.0,
                Opacity = 0.65,
                Color = Colors.White
            };
            reactionText.RenderTransform = new TranslateTransform();
            petCanvas.Children.Add(reactionText);

            for (int i = 0; i < sleepLetters.Length; i++)
            {
                sleepLetters[i] = new TextBlock
                {
                    Text = "Z",
                    FontSize = 12.0 + i * 2.0,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(167, 215, 249)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    RenderTransform = new TranslateTransform(),
                    IsHitTestVisible = false,
                    Opacity = 0.0
                };
                petCanvas.Children.Add(sleepLetters[i]);
            }

            string berryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "sweet-berries.png");
            if (File.Exists(berryPath))
            {
                berryTransform = new TranslateTransform(0.0, -30.0);
                berryImage = new Image();
                berryImage.Source = LoadBitmap(berryPath);
                berryImage.Width = 24.0;
                berryImage.Height = 24.0;
                berryImage.Stretch = Stretch.Uniform;
                berryImage.HorizontalAlignment = HorizontalAlignment.Right;
                berryImage.VerticalAlignment = VerticalAlignment.Top;
                berryImage.Margin = new Thickness(0.0, 0.0, 3.0, 0.0);
                berryImage.RenderTransform = berryTransform;
                berryImage.IsHitTestVisible = false;
                berryImage.Opacity = 0.0;
                RenderOptions.SetBitmapScalingMode(berryImage, BitmapScalingMode.NearestNeighbor);
                petCanvas.Children.Add(berryImage);
            }

            petWindow.Content = petCanvas;
            petWindow.SourceInitialized += OnSourceInitialized;
            petWindow.MouseLeftButtonDown += OnPetMouseDown;
            petWindow.MouseMove += OnPetMouseMove;
            petWindow.MouseLeftButtonUp += OnPetMouseUp;
            petWindow.LostMouseCapture += OnLostMouseCapture;
            petWindow.MouseEnter += OnMouseEntered;
            petWindow.MouseLeave += delegate { hoverSince = DateTime.MinValue; };
            petWindow.Closed += OnWindowClosed;
            AttachContextMenu();
        }

        private static BitmapImage LoadBitmap(string path)
        {
            BitmapImage bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private void AttachContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;

            MenuItem title = new MenuItem();
            title.Header = "MC Arctic Fox";
            title.IsEnabled = false;
            title.FontWeight = FontWeights.SemiBold;
            menu.Items.Add(title);
            menu.Items.Add(new Separator());

            pauseItem = new MenuItem();
            pauseItem.Header = "Pause roaming";
            pauseItem.Click += delegate
            {
                paused = !paused;
                pauseItem.Header = paused ? "Resume roaming" : "Pause roaming";
                if (paused && (mode == PetMode.Chase || mode == PetMode.Crouch))
                    FinishCursorChase(DateTime.UtcNow);
                if (!paused)
                {
                    lastTick = DateTime.UtcNow;
                    BeginMode(PetMode.Idle, 1.0);
                }
            };
            menu.Items.Add(pauseItem);

            chaseItem = new MenuItem();
            chaseItem.Header = "Chase the cursor";
            chaseItem.IsCheckable = true;
            chaseItem.IsChecked = true;
            chaseItem.Click += delegate
            {
                chaseEnabled = chaseItem.IsChecked;
                if (!chaseEnabled && (mode == PetMode.Chase || mode == PetMode.Crouch))
                    FinishCursorChase(DateTime.UtcNow);
            };
            menu.Items.Add(chaseItem);

            MenuItem stayItem = new MenuItem();
            stayItem.Header = "Stay here with me";
            stayItem.IsCheckable = true;
            stayItem.Click += delegate { SetStayHere(stayItem.IsChecked); };
            menu.Items.Add(stayItem);

            typingItem = new MenuItem();
            typingItem.Header = "React to typing activity";
            typingItem.IsCheckable = true;
            typingItem.IsChecked = typingReactions;
            typingItem.Click += delegate
            {
                typingReactions = SetTypingInput(typingItem.IsChecked);
                typingItem.IsChecked = typingReactions;
                typingEnergy = 0.0;
                lastTap = DateTime.MinValue;
                nextWorkFaceAt = DateTime.MinValue;
                workSquintUntil = DateTime.MinValue;
                typingNod = typingNodVelocity = 0.0;
                if (!typingReactions && mode == PetMode.Focus)
                    BeginMode(PetMode.Idle, 1.0);
            };
            menu.Items.Add(typingItem);

            MenuItem napItem = new MenuItem();
            napItem.Header = "Take a nap";
            napItem.Click += delegate
            {
                paused = false;
                pauseItem.Header = "Pause roaming";
                velocityX = 0.0;
                BeginMode(PetMode.Sleep, 14.0 + random.NextDouble() * 8.0);
            };
            menu.Items.Add(napItem);

            MenuItem playItem = new MenuItem();
            playItem.Header = "Play";
            playItem.Click += delegate
            {
                paused = false;
                pauseItem.Header = "Pause roaming";
                ShowReaction("♪");
                BeginMode(PetMode.Play, 2.4);
            };
            menu.Items.Add(playItem);

            MenuItem berryItem = new MenuItem();
            berryItem.Header = "Give sweet berries";
            berryItem.Click += delegate { GiveBerryTreat(); };
            menu.Items.Add(berryItem);

            menu.Items.Add(new Separator());
            MenuItem exitItem = new MenuItem();
            exitItem.Header = "Let the fox out";
            exitItem.Click += delegate { ExitPet(); };
            menu.Items.Add(exitItem);

            petCanvas.ContextMenu = menu;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr handle = new WindowInteropHelper(petWindow).Handle;
            inputSource = HwndSource.FromHwnd(handle);
            inputSource.AddHook(OnWindowMessage);
            inputBuffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
            typingReactions = SetTypingInput(true);
            typingItem.IsChecked = typingReactions;
            int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(
                handle,
                NativeMethods.GWL_EXSTYLE,
                style | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
            NativeMethods.SetWindowPos(
                handle,
                NativeMethods.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        private void PlaceInitially()
        {
            RefreshWorkArea();
            x = workArea.Left + (workArea.Width - PetSize) * 0.68;
            y = GroundY;
            targetX = x;
            ApplyPosition();
            cursorMotionAnchor = Forms.Cursor.Position;
            lastChasePointer = cursorMotionAnchor;
        }

        private void RefreshWorkArea()
        {
            workArea = SystemParameters.WorkArea;
        }

        private double GroundY
        {
            get { return workArea.Bottom - PetSize * SpriteGround - 2.0; }
        }

        private void StartTimer()
        {
            lastTick = DateTime.UtcNow;
            timer = new DispatcherTimer(DispatcherPriority.Render);
            timer.Interval = TimeSpan.FromMilliseconds(16.0);
            timer.Tick += OnTick;
            timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double deltaSeconds = Math.Min(0.05, Math.Max(0.001, (now - lastTick).TotalSeconds));
            lastTick = now;

            if (!dragCandidate && !petCanvas.ContextMenu.IsOpen) UpdateIdleNap();

            if (paused)
            {
                if (mode == PetMode.BerryTreat) AdvanceBehavior(now);
                if (mode == PetMode.Land && now >= modeEndsAt) BeginMode(PetMode.Sit, 2.0);
                if (IsAirborne && !isDragging) UpdateMovement(now, deltaSeconds);
                else velocityX *= Math.Max(0.0, 1.0 - 9.0 * deltaSeconds);
                UpdatePoseTransform(now, deltaSeconds);
                RenderPet(now);
                ApplyPosition();
                return;
            }

            if (dragCandidate || petCanvas.ContextMenu.IsOpen)
            {
                if (IsAirborne && !isDragging) UpdateMovement(now, deltaSeconds);
                UpdatePoseTransform(now, deltaSeconds);
                RenderPet(now);
                ApplyPosition();
                return;
            }

            RefreshWorkArea();
            UpdateTypingBehavior(now, deltaSeconds);
            NoticeHover(now);
            MaybeNoticeCursor(now);
            UpdateMovement(now, deltaSeconds);
            UpdatePoseTransform(now, deltaSeconds);
            RenderPet(now);

            AdvanceBehavior(now);
            ApplyPosition();
        }

        private static uint? ReadLastInputTick()
        {
            var input = new NativeMethods.LastInputInfo { Size = 8 };
            return NativeMethods.GetLastInputInfo(ref input) ? (uint?)input.Tick : null;
        }

        private void UpdateIdleNap()
        {
            uint? inputTick = ReadLastInputTick();
            if (!inputTick.HasValue) return;
            uint idleMilliseconds = unchecked((uint)Environment.TickCount - inputTick.Value);
            ApplyIdleInput(inputTick.Value, idleMilliseconds);
        }

        private void ApplyIdleInput(uint inputTick, uint idleMilliseconds)
        {
            if (mode == PetMode.Sleep)
            {
                if (sleepInputTick.HasValue && sleepInputTick.Value != inputTick &&
                    idleMilliseconds < IdleNapMilliseconds)
                    BeginMode(PetMode.Sit, 2.0);
                else
                    sleepInputTick = inputTick;
                return;
            }

            if (idleMilliseconds < IdleNapMilliseconds || IsAirborne ||
                mode == PetMode.BerryTreat || mode == PetMode.Petted)
                return;

            velocityX = 0.0;
            BeginMode(PetMode.Sleep, 0.0);
            sleepInputTick = inputTick;
            modeEndsAt = DateTime.MaxValue;
        }

        private void AdvanceBehavior(DateTime now)
        {
            if (now < modeEndsAt)
                return;

            if (mode == PetMode.Crouch && cursorInChaseRange)
            {
                velocityY = -255.0;
                pounceSpeed = Clamp(Math.Abs(crouchTarget - x) * 3.0, 0.0, 90.0);
                BeginMode(PetMode.Pounce, 1.0);
            }
            else if (mode == PetMode.Chase || mode == PetMode.Crouch)
                FinishCursorChase(now);
            else if (mode == PetMode.BerryTreat && !IsAirborne)
            {
                StartJump(PetMode.BerryHop);
                ShowReaction("♥");
            }
            else if (mode == PetMode.Focus || mode == PetMode.Petted || mode == PetMode.Land || mode == PetMode.Sleep)
                BeginMode(PetMode.Sit, 2.0);
            else if (!IsAirborne)
                ChooseNextBehavior();
        }

        private bool SetTypingInput(bool enabled)
        {
            if (enabled == rawInputRegistered)
                return enabled;

            NativeMethods.RawDevice keyboard = new NativeMethods.RawDevice
            {
                Page = 1,
                Usage = 6,
                Flags = enabled ? 0x100u : 1u,
                Window = enabled ? inputSource.Handle : IntPtr.Zero
            };
            uint size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.RawDevice));
            if (NativeMethods.RegisterRawInputDevices(ref keyboard, 1, size))
                rawInputRegistered = enabled;
            else
                Log("Could not change Windows keyboard activity registration.");
            return rawInputRegistered;
        }

        private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != 0x00FF || !typingReactions || inputBuffer == IntPtr.Zero)
                return IntPtr.Zero;

            uint size = 64;
            uint headerSize = (uint)(8 + 2 * IntPtr.Size);
            uint bytes = NativeMethods.GetRawInputData(lParam, 0x10000003, inputBuffer, ref size, headerSize);
            if (bytes >= headerSize + 16 && bytes <= 64 &&
                System.Runtime.InteropServices.Marshal.ReadInt32(inputBuffer) == 1)
            {
                // Only inspect the Windows message kind. Leave the scan code and key value unread.
                int kind = System.Runtime.InteropServices.Marshal.ReadInt32(inputBuffer, (int)headerSize + 8);
                if (kind == 0x0100 || kind == 0x0104)
                    RecordTap(DateTime.UtcNow);
            }
            return IntPtr.Zero;
        }

        private void RecordTap(DateTime now)
        {
            tapInterval = (now - lastTap).TotalSeconds;
            if (tapInterval > 1.0) typingEnergy = 0.0;
            lastTap = now;
            tapSide *= -1;
            typingEnergy = Math.Min(1.0, typingEnergy + 0.18);
            typingNodVelocity = Clamp(typingNodVelocity + tapSide * (10.0 + typingEnergy * 3.0), -19.0, 19.0);
        }

        private void UpdateLiveMotion(double dt)
        {
            // Substeps keep the small spring stable even when a UI frame takes longer.
            int steps = Math.Max(1, (int)Math.Ceiling(dt / 0.012));
            double step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                typingNodVelocity += (-172.0 * typingNod - 19.0 * typingNodVelocity) * step;
                typingNod += typingNodVelocity * step;
            }
            Vector target = mode == PetMode.Focus ? workEyeTarget :
                (mode == PetMode.Idle || mode == PetMode.Sit || mode == PetMode.Curious || mode == PetMode.Crouch ? pointerEyeTarget : new Vector());
            double gazeResponse = mode == PetMode.Focus ? 36.0 : 16.0;
            currentEyeOffset += (target - currentEyeOffset) * (1.0 - Math.Exp(-dt * gazeResponse));
        }

        private void UpdateTypingBehavior(DateTime now, double dt)
        {
            typingEnergy *= Math.Exp(-dt * 1.6);
            if (!typingReactions) return;

            double quiet = (now - lastTap).TotalSeconds;
            if (mode != PetMode.Focus)
            {
                if (quiet > 0.35 || (mode != PetMode.Idle && mode != PetMode.Sit && mode != PetMode.Curious &&
                    mode != PetMode.Walk && mode != PetMode.Run && mode != PetMode.Chase &&
                    mode != PetMode.Crouch && mode != PetMode.Stretch))
                    return;

                BeginMode(PetMode.Focus, 3.0);
                velocityX = 0.0;
                nextWorkTargetAt = DateTime.MinValue;
                workLookUp = 0.4;
                workEyeTarget = new Vector(0.0, -2.0);
                workReactionCount = 0;
                workPauseShown = false;
                ReactToWork(now, "o_o");
            }

            if (quiet < 0.35)
            {
                modeEndsAt = lastTap.AddSeconds(3.0);
                workPauseShown = false;
                if (now >= nextWorkFaceAt && typingEnergy >= 0.36)
                {
                    bool fast = tapInterval < 0.17;
                    string face = fast ? ">_<" : (workReactionCount % 2 == 0 ? "^_^" : "•ᴗ•");
                    ReactToWork(now, face);
                    if (fast) workSquintUntil = now.AddMilliseconds(260);
                }
            }
            else if (!workPauseShown && workReactionCount > 1 && quiet >= 2.0 && quiet < 4.0)
            {
                workPauseShown = true;
                ReactToWork(now, "o_O?");
            }

            if (now >= nextWorkTargetAt && inputSource != null)
            {
                nextWorkTargetAt = now.AddMilliseconds(80);
                UpdateWorkTarget();
            }
        }

        private void ReactToWork(DateTime now, string face)
        {
            workReactionCount++;
            nextWorkFaceAt = now.AddSeconds(1.45);
            ShowReaction(face, true);
        }

        private void UpdateWorkTarget()
        {
            Point screen;
            if (TryGetWorkTarget(inputSource.Handle, out screen))
                AimAtWork(petWindow.PointFromScreen(screen));
        }

        private static bool TryGetWorkTarget(IntPtr petHandle, out Point screen)
        {
            screen = new Point();
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            NativeMethods.WindowRect bounds;
            if (foreground == IntPtr.Zero || foreground == petHandle ||
                !NativeMethods.GetWindowRect(foreground, out bounds) ||
                bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top)
                return false;

            screen = new Point((bounds.Left + bounds.Right) / 2.0, (bounds.Top + bounds.Bottom) / 2.0);
            NativeMethods.GuiThreadInfo info = new NativeMethods.GuiThreadInfo
            {
                Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.GuiThreadInfo))
            };
            if (NativeMethods.GetGUIThreadInfo(0, ref info) && info.Active == foreground && info.Caret != IntPtr.Zero)
            {
                NativeMethods.ScreenPoint caret = new NativeMethods.ScreenPoint
                {
                    X = info.CaretRect.Left,
                    Y = info.CaretRect.Top + (info.CaretRect.Bottom - info.CaretRect.Top) / 2
                };
                if (NativeMethods.ClientToScreen(info.Caret, ref caret) &&
                    caret.X >= bounds.Left && caret.X <= bounds.Right && caret.Y >= bounds.Top && caret.Y <= bounds.Bottom)
                    screen = new Point(caret.X, caret.Y);
            }
            return true;
        }

        private void AimAtWork(Point localTarget)
        {
            double horizontal = localTarget.X - PetSize * 0.50;
            if (Math.Abs(horizontal) > 22.0)
                direction = horizontal > 0.0 ? 1 : -1;
            workLookUp = Clamp((PetSize * 0.57 - localTarget.Y) / 145.0, 0.0, 1.0);
            workEyeTarget = new Vector(Clamp(horizontal / 20.0, -5.0, 5.0),
                Clamp((localTarget.Y - PetSize * 0.49) / 25.0, -5.0, 3.0));
        }

        private void MaybeNoticeCursor(DateTime now)
        {
            if (inputSource == null) return;
            System.Drawing.Point cursor = Forms.Cursor.Position;
            Point localCursor = petWindow.PointFromScreen(new Point(cursor.X, cursor.Y));
            UpdateCursorAttention(now, cursor, localCursor);
        }

        private static int PointerDistance(System.Drawing.Point a, System.Drawing.Point b)
        {
            return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        }

        private void UpdateCursorAttention(DateTime now, System.Drawing.Point cursor, Point localCursor)
        {
            bool moved = PointerDistance(cursor, cursorMotionAnchor) >= 3;
            if (moved)
            {
                cursorMotionAnchor = cursor;
                lastPointerMotion = now;
            }

            AimAtPointer(localCursor);
            cursorDistance = localCursor.X - PetSize * 0.5;
            double distance = Math.Abs(cursorDistance);
            cursorInChaseRange = distance < 520.0 && localCursor.Y >= -260.0 && localCursor.Y <= PetSize + 20.0;
            cursorNearFloor = localCursor.Y >= -70.0;
            if (!chaseEnabled || stayHere || !cursorInChaseRange) return;

            bool available = mode == PetMode.Sit || mode == PetMode.Idle || mode == PetMode.Curious ||
                mode == PetMode.Walk || mode == PetMode.Run ||
                (mode == PetMode.Focus && (now - lastTap).TotalSeconds >= 0.45);
            if (available && moved && distance >= 58.0 &&
                (now - lastAutomaticChase).TotalSeconds >= 0.9 &&
                PointerDistance(cursor, lastChasePointer) >= 12)
            {
                lastAutomaticChase = now;
                lastChasePointer = cursor;
                BeginMode(PetMode.Chase, 3.4);
            }
        }

        private double FollowCursor(DateTime now)
        {
            double distance = Math.Abs(cursorDistance);
            if (!cursorInChaseRange || (mode == PetMode.Crouch &&
                (now - lastPointerMotion).TotalSeconds < 0.16))
            {
                FinishCursorChase(now);
                return 0.0;
            }

            if (mode == PetMode.Crouch) return 0.0;

            // Stop beside the pointer so the fox leaves room to click.
            if (distance > 38.0) direction = cursorDistance > 0.0 ? 1 : -1;
            double goal = Clamp(x + cursorDistance - direction * 46.0, workArea.Left, workArea.Right - PetSize);
            double remaining = goal - x;

            if (distance <= 49.0 || Math.Abs(remaining) <= 4.0 || Math.Sign(remaining) != direction)
            {
                FinishCursorChase(now);
                return 0.0;
            }
            if (cursorNearFloor && distance < 76.0 && (now - lastPointerMotion).TotalSeconds >= 0.23 &&
                Math.Abs(velocityX) < 62.0)
            {
                crouchTarget = goal;
                BeginMode(PetMode.Crouch, 0.15);
                return 0.0;
            }
            return direction * Math.Min(145.0, Math.Abs(remaining) * 3.0);
        }

        private void FinishCursorChase(DateTime now)
        {
            lastAutomaticChase = now;
            lastChasePointer = cursorMotionAnchor;
            BeginMode(PetMode.Sit, 2.5);
        }

        private void AimAtPointer(Point localCursor)
        {
            double dx = localCursor.X - PetSize * 0.5;
            double dy = localCursor.Y - PetSize * 0.49;
            pointerEyeTarget = Math.Abs(dx) <= 210.0 && Math.Abs(dy) <= 190.0
                ? new Vector(Clamp(dx / 14.0, -5.0, 5.0), Clamp(dy / 16.0, -5.0, 4.0))
                : new Vector();
        }

        private void UpdateMovement(DateTime now, double dt)
        {
            double desiredVelocity = 0.0;
            double ground = GroundY;

            if (mode == PetMode.Chase || mode == PetMode.Crouch)
                desiredVelocity = FollowCursor(now);
            else if (mode == PetMode.Walk || mode == PetMode.Run)
            {
                double remaining = targetX - x;
                if (Math.Abs(remaining) < 8.0)
                {
                    velocityX = 0.0;
                    BeginMode(PetMode.Idle, 0.7 + random.NextDouble() * 1.5);
                }
                else
                {
                    direction = remaining > 0.0 ? 1 : -1;
                    desiredVelocity = direction * Math.Min(Math.Abs(remaining) * 3.0, mode == PetMode.Walk ? 54.0 : 116.0);
                }
            }
            else if (mode == PetMode.Pounce)
            {
                desiredVelocity = direction * pounceSpeed;
            }

            double acceleration = mode == PetMode.Crouch || mode == PetMode.Land || mode == PetMode.Sit ? 16.0 :
                (mode == PetMode.Chase ? 15.0 : (mode == PetMode.Run || mode == PetMode.Pounce ? 9.0 : 6.0));
            velocityX += (desiredVelocity - velocityX) * Math.Min(1.0, acceleration * dt);
            x += velocityX * dt;
            if (HasGait)
                stride = (stride + Math.Abs(velocityX) * dt / (35.0 + Clamp((Math.Abs(velocityX) - 50.0) / 65.0, 0.0, 1.0) * 20.0)) % 1.0;

            if (IsAirborne)
            {
                const double gravity = 1450.0;
                y += (velocityY + 0.5 * gravity * dt) * dt;
                velocityY += gravity * dt;
                if (y >= ground)
                {
                    y = ground;
                    velocityY = 0.0;
                    if (mode == PetMode.Drop)
                    {
                        BeginMode(PetMode.Annoyed, annoyedDrop ? 1.9 : 0.95);
                    }
                    else if (mode == PetMode.Pounce || IsHop)
                    {
                        if (mode == PetMode.Pounce)
                        {
                            lastAutomaticChase = now;
                            lastChasePointer = cursorMotionAnchor;
                        }
                        BeginMode(PetMode.Land, 0.42);
                    }
                }
            }
            else
            {
                y = ground;
            }

            if (x < workArea.Left)
            {
                x = workArea.Left;
                velocityX = Math.Max(0.0, velocityX);
            }
            else if (x > workArea.Right - PetSize)
            {
                x = workArea.Right - PetSize;
                velocityX = Math.Min(0.0, velocityX);
            }
        }

        private bool HasGait
        {
            get { return mode == PetMode.Walk || mode == PetMode.Run || mode == PetMode.Chase; }
        }

        private bool IsHop
        {
            get { return mode == PetMode.Jump || mode == PetMode.BerryHop; }
        }

        private bool IsAirborne
        {
            get { return IsHop || mode == PetMode.Pounce || mode == PetMode.Drop || y < GroundY - 0.5; }
        }

        private double ModeAge(DateTime now)
        {
            return Math.Max(0.0, (now - modeStartedAt).TotalSeconds);
        }

        private void UpdatePoseTransform(DateTime now, double dt)
        {
            double age = ModeAge(now);
            double angle = 0.0;
            double scaleY = 1.0;
            double scaleX = 1.0;
            double lift = 0.0;

            if (mode == PetMode.Dragged || mode == PetMode.Drop)
            {
                dragLean *= Math.Exp(-dt * 5.5);
                angle = dragLean + Math.Sin(age * 9.0) * 6.0 * Math.Exp(-age * 1.6);
                scaleY = 1.05;
                scaleX = 0.94;
            }
            else if (mode == PetMode.Crouch || mode == PetMode.Land)
            {
                angle = direction * (mode == PetMode.Crouch ? 7.0 : 4.0);
                scaleY = mode == PetMode.Crouch ? 0.91 : 0.92 + 0.08 * Math.Min(age / 0.35, 1.0);
                scaleX = 1.035;
            }
            else if (mode == PetMode.Pounce || IsHop)
            {
                angle = direction * Clamp(velocityY * 0.027, -8.0, 9.0);
                scaleX = 1.035;
                scaleY = 0.97;
            }
            else if (mode == PetMode.Play)
            {
                double beat = age - 0.58;
                double hop = beat >= 0 && beat < 0.61 ? Math.Sin(beat * Math.PI / 0.61) : 0.0;
                angle = direction * (age < 0.58 ? 3.0 : -4.0 * hop);
                scaleY = age < 0.58 ? 0.96 : 1.0;
                lift = -15.0 * hop;
            }
            else if (mode == PetMode.Petted)
            {
                double settle = Math.Exp(-age * 1.8);
                angle = direction * Math.Sin(age * 3.0) * settle * 4.0;
                scaleY = 1.0 - 0.045 * Math.Sin(Math.Min(age / 0.7, 1.0) * Math.PI);
            }
            else if (mode == PetMode.Annoyed)
            {
                angle = Math.Sin(age * 18.0) * 7.0 * Math.Exp(-age * 2.7);
                scaleY = 0.92 + 0.08 * Math.Min(age, 1.0);
            }
            else if (mode == PetMode.Focus)
            {
                angle = -direction * (2.0 + workLookUp * 5.0);
            }
            else if (mode == PetMode.Curious)
            {
                angle = direction * 2.0 * Math.Sin(Math.Min(1.0, age / 0.25) * Math.PI * 0.5);
            }

            double ease = 1.0 - Math.Exp(-dt * 20.0);
            UpdateLiveMotion(dt);
            if (mode == PetMode.Focus)
            {
                angle += typingNod * 2.0;
                scaleY += Math.Abs(typingNod) * 0.052;
            }
            petTilt.Angle += (angle - petTilt.Angle) * ease;
            currentFlip.ScaleY += (scaleY - currentFlip.ScaleY) * ease;
            double turnRate = mode == PetMode.Focus && age < 0.22 ? 20.0 : 10.0;
            turnProgress += Clamp(direction - turnProgress, -dt * turnRate, dt * turnRate);
            currentFlip.ScaleX += (scaleX - currentFlip.ScaleX) * ease;
            spriteLift.Y += (lift - spriteLift.Y) * ease;
        }

        private void ChooseNextBehavior()
        {
            if (stayHere)
            {
                BeginMode(PetMode.Sit, 12.0);
                return;
            }

            if (mode == PetMode.Sit)
            {
                ChooseRoamTarget();
                BeginMode(PetMode.Walk, 7.0);
                return;
            }

            int choice = random.Next(100);
            if (choice < 33)
            {
                BeginMode(PetMode.Idle, 4.0 + random.NextDouble() * 5.0);
            }
            else if (choice < 50)
            {
                ChooseRoamTarget();
                BeginMode(PetMode.Walk, 7.0);
            }
            else if (choice < 53)
            {
                ChooseRoamTarget();
                BeginMode(PetMode.Run, 5.0);
            }
            else if (choice < 76)
            {
                BeginMode(PetMode.Sit, 2.0 + random.NextDouble() * 2.0);
            }
            else if (choice < 82)
            {
                BeginMode(PetMode.Stretch, 2.4);
            }
            else if (choice < 85)
            {
                BeginMode(PetMode.Play, 1.8 + random.NextDouble() * 1.5);
            }
            else if (choice < 89)
            {
                BeginMode(PetMode.Curious, 2.0 + random.NextDouble() * 2.0);
            }
            else if (choice < 98)
            {
                BeginMode(PetMode.Idle, 4.0 + random.NextDouble() * 5.0);
            }
            else
            {
                StartJump();
            }
        }

        private void StartJump(PetMode hop = PetMode.Jump)
        {
            velocityX = 0.0;
            velocityY = hop == PetMode.BerryHop ? -305.0 : -325.0;
            BeginMode(hop, 1.0);
        }

        private void ChooseRoamTarget()
        {
            double padding = 25.0;
            targetX = workArea.Left + padding + random.NextDouble() * Math.Max(1.0, workArea.Width - PetSize - padding * 2.0);
            if (Math.Abs(targetX - x) < 100.0)
                targetX = Clamp(x + (random.Next(2) == 0 ? -1.0 : 1.0) * (160.0 + random.NextDouble() * 260.0), workArea.Left, workArea.Right - PetSize);
            direction = targetX >= x ? 1 : -1;
        }

        private void BeginMode(PetMode newMode, double seconds)
        {
            mode = newMode;
            modeStartedAt = DateTime.UtcNow;
            modeEndsAt = modeStartedAt.AddSeconds(seconds);
            if (newMode == PetMode.Sleep)
            {
                sleepInputTick = ReadLastInputTick();
                reactionText.BeginAnimation(UIElement.OpacityProperty, null);
                reactionText.Opacity = 0.0;
            }

            if (y > GroundY)
                y = GroundY;

        }

        private void RenderPet(DateTime now)
        {
            fox.Pose(mode, now, ModeAge(now), turnProgress, stride, Math.Abs(velocityX), currentEyeOffset, typingNod, velocityY, now < workSquintUntil);
            RenderBerry(now);
            RenderSleepLetters(now);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SetTypingInput(false);
            if (inputBuffer != IntPtr.Zero)
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(inputBuffer);
                inputBuffer = IntPtr.Zero;
            }
            base.OnExit(e);
        }

        private void ApplyPosition()
        {
            petWindow.Left = x;
            petWindow.Top = y;
        }

        private void OnPetMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;

            paused = false;
            pauseItem.Header = "Pause roaming";
            dragCandidate = true;
            isDragging = false;
            dragStartedAt = DateTime.UtcNow;
            clickCount = e.ClickCount;
            dragOffset = e.GetPosition(petWindow);
            dragStartScreen = petWindow.PointToScreen(dragOffset);
            dragDistance = 0.0;
            petCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void OnPetMouseMove(object sender, MouseEventArgs e)
        {
            if (!dragCandidate || e.LeftButton != MouseButtonState.Pressed)
                return;

            Point pointerScreen = petWindow.PointToScreen(e.GetPosition(petWindow));
            double fromStartX = pointerScreen.X - dragStartScreen.X;
            double fromStartY = pointerScreen.Y - dragStartScreen.Y;
            dragDistance = Math.Max(dragDistance, Math.Sqrt(fromStartX * fromStartX + fromStartY * fromStartY));

            if (!isDragging && dragDistance > 5.0)
            {
                isDragging = true;
                velocityX = 0.0;
                velocityY = 0.0;
                dragLean = 0.0;
                BeginMode(PetMode.Dragged, 30.0);
                ShowReaction("!");
            }

            if (isDragging)
            {
                System.Drawing.Point cursor = Forms.Cursor.Position;
                Point localCursor = petWindow.PointFromScreen(new Point(cursor.X, cursor.Y));
                double cursorX = petWindow.Left + localCursor.X;
                double cursorY = petWindow.Top + localCursor.Y;
                double oldX = x;
                x = Clamp(cursorX - dragOffset.X, workArea.Left, workArea.Right - PetSize);
                y = Clamp(cursorY - dragOffset.Y, workArea.Top - 8.0, GroundY);
                dragLean = Clamp(dragLean * 0.55 + (x - oldX) * 0.9, -19.0, 19.0);
                ApplyPosition();
            }
            e.Handled = true;
        }

        private void OnPetMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !dragCandidate)
                return;

            bool wasDragging = isDragging;
            dragCandidate = false;
            isDragging = false;
            if (Mouse.Captured == petCanvas)
                Mouse.Capture(null);

            if (wasDragging)
            {
                double heldSeconds = (DateTime.UtcNow - dragStartedAt).TotalSeconds;
                ReleaseFox(heldSeconds > 0.8 || dragDistance > 90.0);
            }
            else if (clickCount >= 2)
            {
                if (!IsAirborne) StartJump();
            }
            else
            {
                PetFox();
            }
            e.Handled = true;
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            bool wasDragging = isDragging;
            dragCandidate = false;
            isDragging = false;
            if (!wasDragging)
                return;
            ReleaseFox(true);
        }

        private void ReleaseFox(bool irritated)
        {
            annoyedDrop = irritated;
            velocityY = 0.0;
            ShowReaction(irritated ? ">_<" : "!", irritated);
            BeginMode(y < GroundY - 0.5 ? PetMode.Drop : PetMode.Annoyed, irritated ? 1.9 : 0.95);
        }

        private void OnMouseEntered(object sender, MouseEventArgs e)
        {
            hoverSince = DateTime.UtcNow;
            hoverAcknowledged = false;
        }

        private void NoticeHover(DateTime now)
        {
            if (hoverSince == DateTime.MinValue || hoverAcknowledged || (now - hoverSince).TotalSeconds < 0.22 ||
                (mode != PetMode.Idle && mode != PetMode.Sit))
                return;

            hoverAcknowledged = true;
            if (inputSource != null)
            {
                double offset = Mouse.GetPosition(petWindow).X - PetSize / 2.0;
                if (Math.Abs(offset) > 22.0) direction = offset > 0.0 ? 1 : -1;
            }
            BeginMode(PetMode.Curious, 1.6);
        }

        private void PetFox()
        {
            ShowReaction("♥");
            BeginMode(PetMode.Petted, 1.7);
        }

        private void SetStayHere(bool enabled)
        {
            stayHere = enabled;
            if (enabled && (HasGait || mode == PetMode.Crouch))
            {
                velocityX = 0.0;
                BeginMode(PetMode.Sit, 12.0);
            }
        }

        private void GiveBerryTreat()
        {
            velocityX = 0.0;
            reactionText.BeginAnimation(UIElement.OpacityProperty, null);
            reactionText.Opacity = 0.0;
            BeginMode(PetMode.BerryTreat, 1.45);
        }

        private void RenderSleepLetters(DateTime now)
        {
            double age = ModeAge(now);
            for (int i = 0; i < sleepLetters.Length; i++)
            {
                TextBlock letter = sleepLetters[i];
                double localAge = age - 0.35 - i * 0.38;
                if (mode != PetMode.Sleep || localAge < 0.0)
                {
                    letter.Opacity = 0.0;
                    continue;
                }

                double progress = (localAge % 2.1) / 1.45;
                if (progress >= 1.0)
                {
                    letter.Opacity = 0.0;
                    continue;
                }
                letter.Opacity = Math.Min(1.0, progress * 7.0) * (1.0 - progress);
                var offset = (TranslateTransform)letter.RenderTransform;
                offset.X = 65.0 + turnProgress * (14.0 + progress * 21.0);
                offset.Y = 67.0 - progress * 46.0;
            }
        }

        private void RenderBerry(DateTime now)
        {
            if (berryImage == null) return;
            double age = ModeAge(now);
            if (mode != PetMode.BerryTreat || age >= 0.70)
            {
                berryImage.Opacity = 0.0;
                return;
            }

            double progress = Math.Min(1.0, age / 0.60);
            berryImage.Opacity = Math.Min(1.0, (0.70 - age) / 0.10);
            Point muzzle = fox.MuzzleOnScreen(PetSize);
            double startX = PetSize * 0.5 + 36.0 * turnProgress;
            berryTransform.X = startX + (muzzle.X - startX) * progress - (PetSize - 15.0);
            berryTransform.Y = muzzle.Y - 12.0 - 34.0 * (1.0 - progress * progress);
        }

        private void ShowReaction(string text)
        {
            ShowReaction(text, false);
        }

        private void ShowReaction(string text, bool workFace)
        {
            reactionText.Text = text;
            reactionText.FontSize = workFace ? 21.0 : 31.0;
            reactionText.Margin = new Thickness(0.0, workFace ? 18.0 : 3.0, 0.0, 0.0);
            reactionText.BeginAnimation(UIElement.OpacityProperty, null);
            TranslateTransform transform = reactionText.RenderTransform as TranslateTransform;
            if (transform != null)
            {
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = 0.0;
                DoubleAnimation rise = new DoubleAnimation(0.0, workFace ? -10.0 : -22.0, TimeSpan.FromMilliseconds(1050.0));
                rise.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                transform.BeginAnimation(TranslateTransform.YProperty, rise);
            }

            reactionText.Opacity = 1.0;
            DoubleAnimation fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(1150.0));
            fade.BeginTime = TimeSpan.FromMilliseconds(230.0);
            reactionText.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private void ExitPet()
        {
            if (shuttingDown)
                return;
            shuttingDown = true;
            if (timer != null)
                timer.Stop();
            petWindow.Close();
            Shutdown();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (timer != null)
                timer.Stop();
            if (instanceMutex != null)
            {
                try { instanceMutex.ReleaseMutex(); }
                catch (ApplicationException) { }
                instanceMutex.Dispose();
                instanceMutex = null;
            }
            if (!shuttingDown)
            {
                shuttingDown = true;
                Shutdown();
            }
        }
    }
}
