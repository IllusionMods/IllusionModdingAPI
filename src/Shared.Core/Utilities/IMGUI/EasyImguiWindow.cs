using BepInEx.Configuration;
using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAPI.Utilities
{
    /// <summary>
    /// An abstraction for IMGUI windows that handles all of the extra stuff like dragging, scaling and tooltips.
    /// Remember to call OnGUI in your MonoBehaviour's OnGUI method!
    /// Turn drawing the window on and off by setting the Enable property (off by default).
    /// </summary>
    public abstract class EasyImguiWindow
    {
        #region Factory

        /// <summary>
        /// Creates a new EasyImguiWindow instance without the need of creating a new custom class.
        /// Remember to call its OnGUI in your MonoBehaviour's OnGUI method!
        /// </summary>
        /// <param name="title">The window title.</param>
        /// <param name="drawContents">An action that draws the contents of the window (use GUILayout).</param>
        /// <param name="getDefaultWindowRect">A function that returns the default rectangle for the window. Screen area is provided as parameter.</param>
        /// <returns>A new instance of ImguiWindowLite.</returns>
        public static EasyImguiWindow Create([NotNull] string title, [NotNull] Action<EasyImguiWindow> drawContents, [NotNull] Func<Rect, Rect> getDefaultWindowRect)
        {
            return new EasyImguiWindowImpl(title, drawContents, getDefaultWindowRect);
        }

        /// <summary>
        /// Creates a new EasyImguiWindow instance with ability to automatically save window rect and enabled state without the need of creating a new custom class.
        /// Remember to call its OnGUI in your MonoBehaviour's OnGUI method!
        /// </summary>
        /// <param name="title">The window title.</param>
        /// <param name="drawContents">The action used to render the window's contents.</param>
        /// <param name="getDefaultWindowRect">A function that returns the default window rectangle. Screen area is provided as parameter.</param>
        /// <param name="windowRectSetting">The configuration entry for the window's rectangle. Set to null if you do not want window rect to be stored.</param>
        /// <param name="enableSetting">An optional configuration entry to enable or disable the window. Set to null if you do not want enabled state to be stored.</param>
        /// <returns>A new instance of ImguiWindowLite.</returns>
        public static EasyImguiWindow Create([NotNull] string title, [NotNull] Action<EasyImguiWindow> drawContents, [NotNull] Func<Rect, Rect> getDefaultWindowRect, ConfigEntry<Rect> windowRectSetting, ConfigEntry<bool> enableSetting = null)
        {
            return new EasyImguiWindowImplConfig(title, drawContents, getDefaultWindowRect, windowRectSetting, enableSetting);
        }

        private class EasyImguiWindowImpl : EasyImguiWindow
        {
            private readonly Action<EasyImguiWindow> _drawContents;
            private readonly Func<Rect, Rect> _getDefaultWindowRect;

            public EasyImguiWindowImpl([NotNull] string title, [NotNull] Action<EasyImguiWindow> drawContents, [NotNull] Func<Rect, Rect> getDefaultWindowRect)
            {
                Title = title ?? throw new ArgumentNullException(nameof(title));
                _drawContents = drawContents ?? throw new ArgumentNullException(nameof(drawContents));
                _getDefaultWindowRect = getDefaultWindowRect ?? throw new ArgumentNullException(nameof(getDefaultWindowRect));
                ResetWindowRect();
            }
            protected override Rect GetDefaultWindowRect(Rect screenRect)
            {
                return _getDefaultWindowRect(screenRect);
            }

            protected override void DrawContents()
            {
                _drawContents(this);
            }
        }
        private sealed class EasyImguiWindowImplConfig : EasyImguiWindowImpl
        {
            private static readonly List<EasyImguiWindowImplConfig> UpdatesPending;
            private static readonly System.Timers.Timer UpdateTimer;
            static EasyImguiWindowImplConfig()
            {
                UpdatesPending = new List<EasyImguiWindowImplConfig>(2);
                UpdateTimer = new System.Timers.Timer(700);
                UpdateTimer.AutoReset = false;
                UpdateTimer.Stop();
                UpdateTimer.Elapsed += (sender, e) =>
                {
                    lock (UpdatesPending)
                    {
                        foreach (var setting in UpdatesPending)
                            setting.UpdateConfig();
                        UpdatesPending.Clear();
                    }
                };
            }

            private static void QueueValueChanged(EasyImguiWindowImplConfig window)
            {
                lock (UpdatesPending)
                {
                    if (!UpdatesPending.Contains(window))
                        UpdatesPending.Add(window);
                    UpdateTimer.Stop();
                    UpdateTimer.Start();
                }
            }

            private readonly ConfigEntry<Rect> _windowRectSetting;
            private readonly ConfigEntry<bool> _enableSetting;
            private Rect _windowRect;
            private bool _enabled;

            public EasyImguiWindowImplConfig([NotNull] string title, [NotNull] Action<EasyImguiWindow> drawContents, [NotNull] Func<Rect, Rect> getDefaultWindowRect, ConfigEntry<Rect> windowRectSetting, ConfigEntry<bool> enableSetting = null) : base(title, drawContents, getDefaultWindowRect)
            {
                _windowRectSetting = windowRectSetting;
                _enableSetting = enableSetting;
                if (_windowRectSetting != null) _windowRect = _windowRectSetting.Value;
                if (_enableSetting != null) _enabled = _enableSetting.Value;
            }

            public override bool Enabled
            {
                get => _enabled;
                set
                {
                    if (_enabled != value)
                    {
                        _enabled = value;
                        if (_enableSetting != null)
                            QueueValueChanged(this);
                    }
                }
            }

            public override Rect WindowRect
            {
                get => _windowRect;
                set
                {
                    if (_windowRect != value)
                    {
                        _windowRect = value;
                        if (_windowRectSetting != null)
                            QueueValueChanged(this);
                    }
                }
            }

            private void UpdateConfig()
            {
                if (_windowRectSetting != null) _windowRectSetting.Value = _windowRect;
                if (_enableSetting != null) _enableSetting.Value = _enabled;
            }
        }

        #endregion

        /// <summary>
        /// Base constructor
        /// </summary>
        protected EasyImguiWindow()
        {
            WindowId = base.GetHashCode();
        }

        /// <summary>
        /// Make sure to call base.OnGUI when overriding!
        /// </summary>
        public virtual void OnGUI()
        {
            var skin = GUI.skin;
            GUI.skin = Skin ?? (Skin = IMGUIUtils.SolidBackgroundGuiSkin);

            WindowRect = GUILayout.Window(WindowId, WindowRect, DrawContentsInt, Title);

            GUI.skin = skin;
        }

        private void DrawContentsInt(int id)
        {
            int visibleAreaSize = GUI.skin.window.border.top - 4;// 10;
            if (GUI.Button(new Rect(WindowRect.width - visibleAreaSize - 2, 2, visibleAreaSize, visibleAreaSize), "X"))
            {
                Enabled = false;
                return;
            }

            try
            {
                DrawContents();
                IMGUIUtils.DrawTooltip(WindowRect);
            }
            catch (Exception ex)
            {
                // Ignore mismatch exceptions caused by virtual lists, there will be a unity error shown anyway
                if (!ex.Message.Contains("GUILayout"))
                    KoikatuAPI.Logger.LogError($"[{Title ?? GetType().FullName}] GUI crash: {ex}");
            }

            WindowRect = IMGUIUtils.DragResizeEatWindow(id, WindowRect);

            if (WindowRect.width < MinimumSize.x)
            {
                var rect = WindowRect;
                rect.width = MinimumSize.x;
                WindowRect = rect;
            }

            if (WindowRect.height < MinimumSize.y)
            {
                var rect = WindowRect;
                rect.height = MinimumSize.y;
                WindowRect = rect;
            }

            var allowedPositions = new Rect(-WindowRect.width + 50, -WindowRect.height + 50, Screen.width - 50, Screen.height - 50);
            if (!allowedPositions.Contains(WindowRect.position, true))
            {
                var rect = WindowRect;
                rect.x = Mathf.Clamp(rect.x, allowedPositions.x, allowedPositions.width);
                rect.y = Mathf.Clamp(rect.y, allowedPositions.y, allowedPositions.height);
                WindowRect = rect;
            }
        }

        /// <summary>
        /// Should return the initial desired size of the window, adjusted to fit inside the screen space.
        /// </summary>
        protected abstract Rect GetDefaultWindowRect(Rect screenRect);

        /// <summary>
        /// Draw contents of the IMGUI window (this is inside the GUILayout.Window func).
        /// Use GUILayout instead of GUI, and expect the window size to change during runtime.
        /// </summary>
        protected abstract void DrawContents();

        /// <summary>
        /// Reset the window rect (position and size) to its default value.
        /// </summary>
        public void ResetWindowRect()
        {
            var screenRect = new Rect(0, 0, Screen.width, Screen.height);
            WindowRect = GetDefaultWindowRect(screenRect);
        }

        /// <summary>
        /// GUI skin used for the window. Defaults to IMGUIUtils.SolidBackgroundGuiSkin.
        /// </summary>
        public GUISkin Skin { get; set; }
        /// <summary>
        /// Title of the window.
        /// </summary>
        public string Title { get; set; }
        /// <summary>
        /// Is the window enabled and should be drawn?
        /// </summary>
        public virtual bool Enabled { get; set; }
        /// <summary>
        /// ID of the window, set to a random number by default.
        /// </summary>
        public int WindowId { get; set; }
        /// <summary>
        /// Position and size of the window.
        /// </summary>
        public virtual Rect WindowRect { get; set; }
        /// <summary>
        /// Minimum size of the window.
        /// </summary>
        public Vector2 MinimumSize { get; set; } = new Vector2(100, 100);
    }
}
