using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace U2MultiPatchHelper
{
    public static class Hook
    {
        private const string BADGE_TAG = "U2MultiPatchBadge";

        private sealed class BadgeBinding
        {
            public DependencyPropertyChangedEventHandler Handler;
            public Image HiddenImage;
        }

        private static readonly ConditionalWeakTable<Button, BadgeBinding> s_badgeBindings =
            new ConditionalWeakTable<Button, BadgeBinding>();

        private sealed class ButtonDef
        {
            public readonly string Label;
            public readonly uint Mask;
            public readonly string SingleEnumName;

            public ButtonDef(string label, uint mask, string singleEnumName)
            {
                Label = label;
                Mask = mask;
                SingleEnumName = singleEnumName;
            }
        }

        // Confirmed against Ultimate 2 Wireless hardware (XInput mode):
        //   A=0x2000, B=0x1000, X=0x0010, Y=0x0020, R2(RT)=0x8000, HOME=0x20000.
        //   Matches AdvanceSuper.Mode.KeyMap enum (KeyMap_X=0x10, KeyMap_Y=0x20,
        //   KeyMap_R2=0x8000, KeyMap_Home=0x20000).
        //   In Switch mode (gamepad_mode == 0): A/B and X/Y are swapped by the controller.
        private static ButtonDef[] GetButtonDefs(bool isSwitchLayout)
        {
            uint aMask = isSwitchLayout ? 0x1000u : 0x2000u;
            uint bMask = isSwitchLayout ? 0x2000u : 0x1000u;
            uint xMask = isSwitchLayout ? 0x0020u : 0x0010u;
            uint yMask = isSwitchLayout ? 0x0010u : 0x0020u;

            return new ButtonDef[]
            {
                new ButtonDef("A", aMask, "A"),
                new ButtonDef("B", bMask, "B"),
                new ButtonDef("X", xMask, "X"),
                new ButtonDef("Y", yMask, "Y"),
                new ButtonDef("L", 0x0400u, "L"),
                new ButtonDef("R", 0x0800u, "R"),
                new ButtonDef("L2", 0x4000u, "L2"),
                new ButtonDef("R2", 0x8000u, "R2"),
                new ButtonDef("L3", 0x0002u, "L3"),
                new ButtonDef("R3", 0x0004u, "R3"),
                new ButtonDef("SELECT", 0x0008u, "SELECT"),
                new ButtonDef("START", 0x0001u, "START"),
                new ButtonDef("HOME", 0x20000u, "switchHome"),
                new ButtonDef("Up", 0x0200u, "Up"),
                new ButtonDef("Down", 0x0100u, "Down"),
                new ButtonDef("Left", 0x0080u, "Left"),
                new ButtonDef("Right", 0x0040u, "Right"),
            };
        }

        private static bool IsSwitchLayout(Assembly asm)
        {
            try
            {
                Type u2Adv = asm.GetType("AdvanceSuper.Advances.Ultimate2_4Advance2");
                if (u2Adv == null) return false;
                object inst = u2Adv.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (inst == null) return false;
                FieldInfo recField = u2Adv.GetField("read_info_record_t", BindingFlags.Public | BindingFlags.Instance);
                if (recField == null) return false;
                object rec = recField.GetValue(inst);
                if (rec == null) return false;
                FieldInfo modeField = rec.GetType().GetField("gamepad_mode", BindingFlags.Public | BindingFlags.Instance);
                if (modeField == null) return false;
                ushort mode = Convert.ToUInt16(modeField.GetValue(rec));
                return mode == 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsUltimate2(Assembly asm)
        {
            try
            {
                Type vidpid = asm.GetType("AdvanceSuper.Hid.VIDPID");
                if (vidpid == null) return false;
                ushort cur = Convert.ToUInt16(vidpid.GetField("PID_Current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null));
                ushort u2 = Convert.ToUInt16(vidpid.GetField("PID_Ultimate2", BindingFlags.Public | BindingFlags.Static)?.GetValue(null));
                return cur == u2 && cur != 0;
            }
            catch
            {
                return false;
            }
        }

        private static int PopCount(uint v)
        {
            int c = 0;
            while (v != 0)
            {
                v &= (v - 1);
                c++;
            }
            return c;
        }

        public static string FormatMask(uint mask, bool isSwitchLayout)
        {
            if (mask == 0) return "None";
            ButtonDef[] defs = GetButtonDefs(isSwitchLayout);
            List<string> names = new List<string>();
            uint rem = mask;
            foreach (ButtonDef d in defs)
            {
                if (d.Mask != 0 && (rem & d.Mask) == d.Mask)
                {
                    names.Add(d.Label);
                    rem &= ~d.Mask;
                }
            }
            if (rem != 0)
            {
                names.Add("0x" + rem.ToString("X"));
            }
            return string.Join("+", names);
        }

        private static List<ButtonDef> GetActiveButtonDefs(uint mask, bool isSwitchLayout)
        {
            List<ButtonDef> active = new List<ButtonDef>();
            foreach (ButtonDef d in GetButtonDefs(isSwitchLayout))
            {
                if (d.Mask != 0 && (mask & d.Mask) == d.Mask)
                {
                    active.Add(d);
                }
            }
            return active;
        }

        private static object GetSettingMenuView(Assembly asm)
        {
            Type sConstType = asm.GetType("AdvanceSuper.Data.S_Const");
            return sConstType?.GetField("settingMenuView", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        }

        private static void CloseInlineFrame(object settingMenu)
        {
            if (settingMenu == null) return;
            MethodInfo removeView = settingMenu.GetType().GetMethod("RemoveView", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (removeView != null)
            {
                removeView.Invoke(settingMenu, null);
                return;
            }
            // Manual fallback if RemoveView signature changed
            FieldInfo frameField = settingMenu.GetType().GetField("frame7", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo gridField = settingMenu.GetType().GetField("mainGird", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (frameField?.GetValue(settingMenu) is Frame f && gridField?.GetValue(settingMenu) is Panel p)
            {
                p.Children.Remove(f);
                frameField.SetValue(settingMenu, null);
            }
        }

        private static void OpenOriginalMappingUi(object settingMenu, object targetKeyType)
        {
            if (settingMenu == null) return;
            MethodInfo show = settingMenu.GetType().GetMethod("showMappingSettingController",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { targetKeyType.GetType() },
                null);
            show?.Invoke(settingMenu, new object[] { targetKeyType });
        }

        private static BitmapImage TryLoadOfficialButtonImage(Assembly asm, Type btnEnumType, string enumName, bool isSelected)
        {
            try
            {
                Type imgEng = asm.GetType("AdvanceSuper.Mode.MappingImageEngineer");
                if (imgEng == null) return null;
                object enumVal = Enum.Parse(btnEnumType, enumName);
                string asmName = asm.GetName().Name ?? "8BitDo Ultimate Software V2";

                // 1. Prefer mapping setting icon (square, clean) via pack URI so it resolves from helper assembly
                MethodInfo getSettingStr = imgEng.GetMethod("getMappingSettingString", BindingFlags.Public | BindingFlags.Static);
                if (getSettingStr != null)
                {
                    string key = getSettingStr.Invoke(null, new object[] { enumVal, isSelected }) as string;
                    if (!string.IsNullOrEmpty(key))
                    {
                        BitmapImage img = TryLoadPackOrRelative(asmName, "/Resource/mapping/setmapping/" + key + ".png");
                        if (img != null) return img;
                    }
                }

                // 2. Fallback to MappingView icon
                MethodInfo getMapStr = imgEng.GetMethod("getKeyMapString", BindingFlags.Public | BindingFlags.Static);
                if (getMapStr != null)
                {
                    string key = getMapStr.Invoke(null, new object[] { enumVal, isSelected }) as string;
                    if (!string.IsNullOrEmpty(key))
                    {
                        BitmapImage img = TryLoadPackOrRelative(asmName, "/Resource/mapping/" + key + ".png");
                        if (img != null) return img;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static BitmapImage TryLoadOfficialKeyMapImage(Assembly asm, Type btnEnumType, string enumName, bool isSelected)
        {
            try
            {
                Type imgEng = asm.GetType("AdvanceSuper.Mode.MappingImageEngineer");
                if (imgEng == null) return null;
                object enumVal = Enum.Parse(btnEnumType, enumName);
                string asmName = asm.GetName().Name ?? "8BitDo Ultimate Software V2";

                MethodInfo getMapStr = imgEng.GetMethod("getKeyMapString", BindingFlags.Public | BindingFlags.Static);
                if (getMapStr != null)
                {
                    string key = getMapStr.Invoke(null, new object[] { enumVal, isSelected }) as string;
                    if (!string.IsNullOrEmpty(key))
                    {
                        BitmapImage img = TryLoadPackOrRelative(asmName, "/Resource/mapping/" + key + ".png");
                        if (img != null) return img;
                    }
                }
            }
            catch
            {
            }
            return TryLoadOfficialButtonImage(asm, btnEnumType, enumName, isSelected);
        }

        private static BitmapImage TryLoadPackOrRelative(string asmName, string resPath)
        {
            try
            {
                Uri packUri = new Uri("pack://application:,,,/" + asmName + ";component" + resPath, UriKind.Absolute);
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = packUri;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                return bmp;
            }
            catch
            {
            }
            try
            {
                return new BitmapImage(new Uri(resPath, UriKind.Relative));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Called at the start of MappingView.Mapping_Click.
        /// Returns true if handled (so the original handler should return immediately).
        /// </summary>
        public static bool HandleMappingClick(object mappingView, object sender)
        {
            try
            {
                if (mappingView == null || !(sender is Button btn)) return false;
                Assembly asm = mappingView.GetType().Assembly;
                if (!IsUltimate2(asm)) return false;

                object targetKeyType = btn.Tag;
                if (targetKeyType == null) return false;

                object keyMappingObj = FindKeyMapping(asm, targetKeyType);
                if (keyMappingObj == null) return false;

                FieldInfo rawMaskField = keyMappingObj.GetType().GetField("RawMask", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo mappingProp = keyMappingObj.GetType().GetProperty("Mapping", BindingFlags.Public | BindingFlags.Instance);
                uint currentMask = rawMaskField != null ? Convert.ToUInt32(rawMaskField.GetValue(keyMappingObj)) : 0u;
                bool isSwitch = IsSwitchLayout(asm);

                Action<uint> applyMask = (newMask) =>
                {
                    if (rawMaskField != null)
                    {
                        rawMaskField.SetValue(keyMappingObj, newMask);
                    }
                    object singleEnumVal = ResolveSingleEnumValue(targetKeyType.GetType(), newMask, isSwitch);
                    if (mappingProp != null && singleEnumVal != null)
                    {
                        mappingProp.SetValue(keyMappingObj, singleEnumVal);
                    }
                    SaveAndSyncUltimate2(asm, targetKeyType, mappingView);
                };

                // Prefer inline official-style Page inside SettingMenuView.frame7
                object settingMenu = GetSettingMenuView(asm);
                if (TryShowInlineOfficialPage(asm, settingMenu, targetKeyType, currentMask, isSwitch, applyMask))
                {
                    return true;
                }

                // Fallback: standalone dark WPF dialog if official frame/styles are unavailable
                Window owner = Window.GetWindow(btn);
                bool confirmed, useOriginalUi;
                uint resultMask;
                ShowFallbackDialog(owner, targetKeyType.ToString(), currentMask, isSwitch, out confirmed, out resultMask, out useOriginalUi);
                if (useOriginalUi) return false;
                if (confirmed) applyMask(resultMask);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("U2MultiPatch エラー: " + ex.Message, "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return true;
            }
        }

        private static bool TryShowInlineOfficialPage(
            Assembly asm,
            object settingMenu,
            object targetKeyType,
            uint currentMask,
            bool isSwitch,
            Action<uint> onSave)
        {
            if (settingMenu == null) return false;
            FieldInfo frameField = settingMenu.GetType().GetField("frame7", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo gridField = settingMenu.GetType().GetField("mainGird", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (frameField == null || gridField == null) return false;
            if (frameField.GetValue(settingMenu) != null) return true; // already open
            Panel mainGrid = gridField.GetValue(settingMenu) as Panel;
            if (mainGrid == null) return false;

            Style normalStyle = Application.Current?.TryFindResource("MappingSettingButtonStyle_Normal") as Style;
            Style enterStyle = Application.Current?.TryFindResource("MappingSettingButtonStyle_Enter") as Style;
            Style imageStyle = Application.Current?.TryFindResource("MappingSettingImageStyle") as Style;
            if (normalStyle == null || enterStyle == null || imageStyle == null) return false;

            Type btnEnumType = targetKeyType.GetType();
            ButtonDef[] defs = GetButtonDefs(isSwitch);
            uint workingMask = currentMask;

            Brush accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#80D5FF"));
            Brush textMain = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
            Brush textSub = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BBBBBB"));
            Brush panelBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F2124"));
            Brush panelBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3A3D42"));

            Page page = new Page
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CC000000"))
            };

            Border card = new Border
            {
                Width = 720,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = panelBg,
                BorderBrush = panelBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(28, 22, 28, 22)
            };

            DockPanel layout = new DockPanel();

            // Header
            StackPanel headerPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            DockPanel.SetDock(headerPanel, Dock.Top);

            Grid topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock titleText = new TextBlock
            {
                Text = FormatTargetButtonTitle(targetKeyType.ToString()) + "  —  複数ボタン割り当て",
                Foreground = textMain,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold
            };
            Grid.SetColumn(titleText, 0);
            topRow.Children.Add(titleText);

            TextBlock modeBadge = new TextBlock
            {
                Text = isSwitch ? "Switch 配列" : "XInput 配列",
                Foreground = textSub,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(modeBadge, 1);
            topRow.Children.Add(modeBadge);

            headerPanel.Children.Add(topRow);

            TextBlock previewText = new TextBlock
            {
                Foreground = accent,
                FontSize = 13,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            headerPanel.Children.Add(previewText);
            layout.Children.Add(headerPanel);

            // Footer action buttons
            Grid footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            DockPanel.SetDock(footer, Dock.Bottom);

            StackPanel leftActions = new StackPanel { Orientation = Orientation.Horizontal };
            Border classicBtn = CreateFooterButton("単一画面に切替", "#2C2F34", "#BBBBBB", 124, false);
            Border clearBtn = CreateFooterButton("クリア", "#2C2F34", "#BBBBBB", 84, false);
            clearBtn.Margin = new Thickness(10, 0, 0, 0);
            leftActions.Children.Add(classicBtn);
            leftActions.Children.Add(clearBtn);
            Grid.SetColumn(leftActions, 0);
            footer.Children.Add(leftActions);

            StackPanel rightActions = new StackPanel { Orientation = Orientation.Horizontal };
            Border cancelBtn = CreateFooterButton("キャンセル", "#2C2F34", "#BBBBBB", 104, false);
            Border okBtn = CreateFooterButton("保存", "#1B7EC2", "#FFFFFF", 108, true);
            okBtn.Margin = new Thickness(10, 0, 0, 0);
            rightActions.Children.Add(cancelBtn);
            rightActions.Children.Add(okBtn);
            Grid.SetColumn(rightActions, 1);
            footer.Children.Add(rightActions);

            layout.Children.Add(footer);

            // Official-style button icon canvas
            const int gap = 16;
            const int cols = 8;
            const int btnSize = 64;
            int rows = (defs.Length + cols - 1) / cols;

            Canvas iconCanvas = new Canvas
            {
                Width = cols * btnSize + (cols - 1) * gap,
                Height = rows * btnSize + (rows - 1) * gap,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 2)
            };

            List<Action> refreshVisuals = new List<Action>();

            Action updateAll = () =>
            {
                previewText.Text = "選択中: " + FormatMask(workingMask, isSwitch) + "   (0x" + workingMask.ToString("X8") + ")";
                foreach (Action a in refreshVisuals) a();
            };

            for (int i = 0; i < defs.Length; i++)
            {
                ButtonDef d = defs[i];
                int col = i % cols;
                int row = i / cols;
                double left = col * (btnSize + gap);
                double top = row * (btnSize + gap);

                BitmapImage imgNormal = TryLoadOfficialButtonImage(asm, btnEnumType, d.SingleEnumName, false);
                BitmapImage imgEnter = TryLoadOfficialButtonImage(asm, btnEnumType, d.SingleEnumName, true);

                Image img = new Image
                {
                    Style = imageStyle,
                    Width = btnSize,
                    Height = btnSize,
                    Source = imgNormal
                };
                Canvas.SetLeft(img, left);
                Canvas.SetTop(img, top);
                iconCanvas.Children.Add(img);

                Button b = new Button
                {
                    Tag = d.Mask,
                    Style = normalStyle,
                    Width = btnSize,
                    Height = btnSize,
                    ToolTip = d.Label
                };
                if (imgNormal == null)
                {
                    b.Content = d.Label;
                    b.Foreground = textMain;
                    b.FontWeight = FontWeights.Bold;
                }
                Canvas.SetLeft(b, left);
                Canvas.SetTop(b, top);
                iconCanvas.Children.Add(b);

                Action syncVisual = () =>
                {
                    bool selected = (workingMask & d.Mask) == d.Mask;
                    b.Style = selected ? enterStyle : normalStyle;
                    if (imgNormal != null && imgEnter != null)
                    {
                        img.Source = selected ? imgEnter : imgNormal;
                    }
                    else
                    {
                        b.BorderBrush = selected ? accent : panelBorder;
                    }
                };
                refreshVisuals.Add(syncVisual);

                b.Click += (s, e) =>
                {
                    workingMask ^= d.Mask;
                    updateAll();
                };
                b.MouseEnter += (s, e) =>
                {
                    b.Cursor = Cursors.Hand;
                    if (imgEnter != null) img.Source = imgEnter;
                };
                b.MouseLeave += (s, e) =>
                {
                    b.Cursor = null;
                    syncVisual();
                };
            }

            updateAll();
            layout.Children.Add(iconCanvas);

            // Wire footer events
            classicBtn.MouseLeftButtonUp += (s, e) =>
            {
                CloseInlineFrame(settingMenu);
                OpenOriginalMappingUi(settingMenu, targetKeyType);
            };
            clearBtn.MouseLeftButtonUp += (s, e) =>
            {
                workingMask = 0u;
                updateAll();
            };
            cancelBtn.MouseLeftButtonUp += (s, e) =>
            {
                CloseInlineFrame(settingMenu);
            };
            okBtn.MouseLeftButtonUp += (s, e) =>
            {
                uint finalMask = workingMask;
                CloseInlineFrame(settingMenu);
                onSave(finalMask);
            };

            card.Child = layout;
            page.Content = card;

            Frame frame = new Frame
            {
                Content = page,
                NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden
            };
            frameField.SetValue(settingMenu, frame);
            mainGrid.Children.Add(frame);
            return true;
        }

        private static Border CreateFooterButton(string text, string bgHex, string fgHex, double width, bool bold)
        {
            Brush normalBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex));
            Brush hoverBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bold ? "#2892DB" : "#3B3F46"));
            Brush normalFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fgHex));

            TextBlock tb = new TextBlock
            {
                Text = text,
                Foreground = normalFg,
                FontSize = 13,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border border = new Border
            {
                Width = width,
                Height = 34,
                CornerRadius = new CornerRadius(6),
                Background = normalBg,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bold ? "#57B4F2" : "#4A4E55")),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = tb
            };

            border.MouseEnter += (s, e) =>
            {
                border.Background = hoverBg;
                tb.Foreground = Brushes.White;
            };
            border.MouseLeave += (s, e) =>
            {
                border.Background = normalBg;
                tb.Foreground = normalFg;
            };
            return border;
        }

        private static string FormatTargetButtonTitle(string enumName)
        {
            switch (enumName)
            {
                case "AS_P1": return "P1 / L4";
                case "AS_P2": return "P2 / R4";
                case "AS_P3": return "P3 / PL";
                case "AS_P4": return "P4 / PR";
                case "switchHome": return "HOME";
                default: return enumName;
            }
        }

        private static object ResolveSingleEnumValue(Type btnEnumType, uint mask, bool isSwitch)
        {
            if (mask == 0 || PopCount(mask) >= 2)
            {
                // Keep Mapping as N for multi-bit values so behavior matches reload from device.
                // The true bitmask is always stored in S_KeyMapping.RawMask.
                return Enum.Parse(btnEnumType, "N");
            }
            foreach (ButtonDef d in GetButtonDefs(isSwitch))
            {
                if (d.Mask == mask)
                {
                    try { return Enum.Parse(btnEnumType, d.SingleEnumName); } catch { }
                }
            }
            return Enum.Parse(btnEnumType, "N");
        }

        private static object FindKeyMapping(Assembly asm, object targetKeyType)
        {
            Type skmsType = asm.GetType("AdvanceSuper.Data.S_KeyMappings");
            object skms = skmsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            IList list = skmsType?.GetProperty("Keymappings", BindingFlags.Public | BindingFlags.Instance)?.GetValue(skms) as IList;
            if (list == null) return null;

            foreach (object item in list)
            {
                if (item == null) continue;
                object t = item.GetType().GetProperty("Type", BindingFlags.Public | BindingFlags.Instance)?.GetValue(item);
                if (t != null && t.Equals(targetKeyType))
                {
                    return item;
                }
            }
            return null;
        }

        private static void SaveAndSyncUltimate2(Assembly asm, object targetKeyType, object mappingView)
        {
            Type u2uiType = asm.GetType("AdvanceSuper.AdvancesUI.Ultimate2_4Advance2UI");
            Type u2AdvType = asm.GetType("AdvanceSuper.Advances.Ultimate2_4Advance2");
            Type sConstType = asm.GetType("AdvanceSuper.Data.S_Const");
            Type settingMenuType = asm.GetType("AdvanceSuper.View.SettingMenuView");

            object u2ui = u2uiType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            string fileName = sConstType?.GetField("filenamenow", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string ?? "";
            object settingMenu = sConstType?.GetField("settingMenuView", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

            u2uiType?.GetMethod("saveCurrentConfig1", BindingFlags.Public | BindingFlags.Instance, null, new Type[] { typeof(string) }, null)
                ?.Invoke(u2ui, new object[] { fileName });
            u2uiType?.GetMethod("saveCurrentConfig", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                ?.Invoke(u2ui, null);

            MethodInfo getSlot = u2uiType?.GetMethod("getUltimate2Index", BindingFlags.Public | BindingFlags.Instance);
            if (u2ui == null || getSlot == null)
            {
                MessageBox.Show("スロット番号の取得に失敗しました (getUltimate2Index が見つかりません)。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            object slotObj = getSlot.Invoke(u2ui, null);
            if (slotObj == null)
            {
                MessageBox.Show("スロット番号の取得結果が空でした。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int slot = Convert.ToInt32(slotObj);

            MethodInfo getIdx = settingMenuType?.GetMethod("getTypeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (settingMenu == null || getIdx == null)
            {
                MessageBox.Show("ボタン種別インデックスの取得に失敗しました (getTypeIndex が見つかりません)。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            object idxObj = getIdx.Invoke(settingMenu, new object[] { targetKeyType });
            if (idxObj == null)
            {
                MessageBox.Show("ボタン種別インデックスの取得結果が空でした。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int typeIndex = Convert.ToInt32(idxObj);

            bool ok = false;
            MethodInfo writeMapKey = u2AdvType?.GetMethod("writeMapKey", BindingFlags.Public | BindingFlags.Static);
            if (writeMapKey == null)
            {
                MessageBox.Show("書き込み API が見つかりませんでした (writeMapKey)。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ok = Convert.ToBoolean(writeMapKey.Invoke(null, new object[] { typeIndex, slot }));

            MethodInfo refresh = mappingView.GetType().GetMethod("RefreshMappingUI", BindingFlags.Public | BindingFlags.Instance);
            refresh?.Invoke(mappingView, null);

            if (!ok)
            {
                MessageBox.Show("実機への書き込みに失敗しました (writeMapKey=false)。接続状態を確認してください。", "Multi-Button Patch", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Called at the end of MappingView.RefreshMappingUI.
        /// Replaces single-button images with official-toned combo badges (shortened when 3+ keys, full text in ToolTip)
        /// by iterating S_Mapping (List&lt;Mapping&gt;).
        /// </summary>
        public static void AfterRefreshMappingUI(object mappingView)
        {
            try
            {
                if (mappingView == null) return;
                Assembly asm = mappingView.GetType().Assembly;
                if (!IsUltimate2(asm)) return;

                FieldInfo canvasField = mappingView.GetType().GetField("myCanvas", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo mappingsField = mappingView.GetType().GetField("S_Mapping", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (canvasField == null || mappingsField == null) return;

                Canvas canvas = canvasField.GetValue(mappingView) as Canvas;
                IList mappings = mappingsField.GetValue(mappingView) as IList;
                if (canvas == null || mappings == null) return;

                // Remove old badges before re-adding
                for (int i = canvas.Children.Count - 1; i >= 0; i--)
                {
                    if (canvas.Children[i] is FrameworkElement fe && BADGE_TAG.Equals(fe.Tag))
                    {
                        canvas.Children.RemoveAt(i);
                    }
                }

                bool isSwitch = IsSwitchLayout(asm);
                foreach (object mObj in mappings)
                {
                    if (mObj == null) continue;
                    Type mt = mObj.GetType();
                    object btnType = mt.GetField("type", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(mObj);
                    Button btn = mt.GetField("button", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(mObj) as Button;
                    Image img = mt.GetField("image", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(mObj) as Image;
                    object dirObj = mt.GetField("buttonDirection", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(mObj);
                    if (btnType == null || btn == null) continue;

                    // Detach any previous IsVisibleChanged handler and restore image visibility
                    // only if it was previously hidden by this patch.
                    if (s_badgeBindings.TryGetValue(btn, out BadgeBinding prevBinding))
                    {
                        if (prevBinding.Handler != null)
                        {
                            btn.IsVisibleChanged -= prevBinding.Handler;
                        }
                        if (prevBinding.HiddenImage != null)
                        {
                            prevBinding.HiddenImage.Visibility = Visibility.Visible;
                        }
                        s_badgeBindings.Remove(btn);
                    }

                    object km = FindKeyMapping(asm, btnType);
                    if (km == null) continue;
                    FieldInfo rawField = km.GetType().GetField("RawMask", BindingFlags.Public | BindingFlags.Instance);
                    if (rawField == null) continue;
                    uint mask = Convert.ToUInt32(rawField.GetValue(km));

                    if (PopCount(mask) < 2)
                    {
                        btn.ToolTip = null;
                        continue;
                    }

                    string fullText = FormatMask(mask, isSwitch);
                    btn.ToolTip = fullText + "  (0x" + mask.ToString("X8") + ")";

                    // Hide official single/empty icon so multi-bit icon strip replaces it cleanly
                    if (img != null)
                    {
                        img.Visibility = Visibility.Hidden;
                    }

                    double left = Canvas.GetLeft(btn);
                    double top = Canvas.GetTop(btn);
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    double bw = !double.IsNaN(btn.Width) && btn.Width > 0 ? btn.Width : (btn.ActualWidth > 0 ? btn.ActualWidth : 40);
                    double bh = !double.IsNaN(btn.Height) && btn.Height > 0 ? btn.Height : (btn.ActualHeight > 0 ? btn.ActualHeight : 28);

                    // Build horizontal strip of official mini button icons joined by "+"
                    List<ButtonDef> activeDefs = GetActiveButtonDefs(mask, isSwitch);
                    int shownCount = activeDefs.Count <= 3 ? activeDefs.Count : 2;
                    int hiddenCount = activeDefs.Count - shownCount;

                    StackPanel strip = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    Type btnEnumType = btnType.GetType();
                    Brush plusBrush = new SolidColorBrush(Color.FromRgb(190, 210, 225));
                    Style officialImgStyle = img?.Style ?? (Application.Current?.TryFindResource("MappingImageStyle") as Style);

                    for (int idx = 0; idx < shownCount; idx++)
                    {
                        if (idx > 0)
                        {
                            strip.Children.Add(new TextBlock
                            {
                                Text = "+",
                                Foreground = plusBrush,
                                FontSize = 12,
                                FontWeight = FontWeights.Bold,
                                VerticalAlignment = VerticalAlignment.Center,
                                Margin = new Thickness(1, 0, 1, 0)
                            });
                        }

                        ButtonDef d = activeDefs[idx];
                        BitmapImage miniBmp = TryLoadOfficialKeyMapImage(asm, btnEnumType, d.SingleEnumName, false);
                        if (miniBmp != null)
                        {
                            Image iconImg = new Image
                            {
                                Source = miniBmp,
                                Stretch = Stretch.Uniform,
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            if (officialImgStyle != null)
                            {
                                iconImg.Style = officialImgStyle;
                            }
                            else
                            {
                                iconImg.Width = 36.0;
                                iconImg.Height = 36.0;
                            }
                            strip.Children.Add(iconImg);
                        }
                        else
                        {
                            strip.Children.Add(new TextBlock
                            {
                                Text = d.Label,
                                Foreground = Brushes.White,
                                FontSize = 11,
                                FontWeight = FontWeights.SemiBold,
                                VerticalAlignment = VerticalAlignment.Center
                            });
                        }
                    }

                    if (hiddenCount > 0)
                    {
                        strip.Children.Add(new TextBlock
                        {
                            Text = "+" + hiddenCount,
                            Foreground = new SolidColorBrush(Color.FromRgb(128, 213, 255)),
                            FontSize = 11,
                            FontWeight = FontWeights.Bold,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(3, 0, 1, 0)
                        });
                    }

                    // Show any unknown extra bits in hex
                    uint knownMask = 0u;
                    foreach (ButtonDef d in activeDefs) knownMask |= d.Mask;
                    uint rem = mask & ~knownMask;
                    if (rem != 0)
                    {
                        strip.Children.Add(new TextBlock
                        {
                            Text = "+0x" + rem.ToString("X"),
                            Foreground = Brushes.White,
                            FontSize = 10,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(3, 0, 1, 0)
                        });
                    }

                    Border badge = new Border
                    {
                        Tag = BADGE_TAG,
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(0),
                        MinHeight = 24,
                        IsHitTestVisible = false,
                        Visibility = btn.Visibility,
                        Child = strip
                    };

                    badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    double badgeW = badge.DesiredSize.Width;
                    double badgeH = badge.DesiredSize.Height;

                    string dirName = dirObj != null ? dirObj.ToString() : "";
                    double badgeLeft;
                    if (dirName.EndsWith("Left"))
                    {
                        badgeLeft = left + bw - badgeW;
                    }
                    else if (dirName.EndsWith("Right"))
                    {
                        badgeLeft = left;
                    }
                    else
                    {
                        badgeLeft = left + (bw - badgeW) / 2.0;
                    }
                    double badgeTop = top + (bh - badgeH) / 2.0;

                    Canvas.SetLeft(badge, badgeLeft);
                    Canvas.SetTop(badge, badgeTop);
                    Panel.SetZIndex(badge, 999);
                    canvas.Children.Add(badge);

                    // Keep badge & hidden single-icon synced with Front/Back tab switches
                    DependencyPropertyChangedEventHandler visHandler = (s, e) =>
                    {
                        badge.Visibility = btn.Visibility;
                        if (img != null)
                        {
                            img.Visibility = Visibility.Hidden;
                        }
                    };
                    btn.IsVisibleChanged += visHandler;
                    s_badgeBindings.Add(btn, new BadgeBinding
                    {
                        Handler = visHandler,
                        HiddenImage = img
                    });
                }
            }
            catch
            {
                // Non-fatal UI badge overlay error
            }
        }

        private static void ShowFallbackDialog(
            Window owner,
            string buttonTitle,
            uint currentMask,
            bool isSwitch,
            out bool confirmed,
            out uint resultMask,
            out bool useOriginalUi)
        {
            confirmed = false;
            resultMask = currentMask;
            useOriginalUi = false;

            ButtonDef[] defs = GetButtonDefs(isSwitch);
            List<CheckBox> boxes = new List<CheckBox>();

            Window win = new Window
            {
                Title = "複数ボタン割り当て: " + buttonTitle,
                Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = 420,
                Height = 470,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(32, 34, 38)),
                Foreground = Brushes.White
            };

            DockPanel root = new DockPanel { Margin = new Thickness(14) };

            TextBlock header = new TextBlock
            {
                Text = "対象ボタン: " + buttonTitle + (isSwitch ? "  (Switch 配列)" : "  (XInput 配列)"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 6)
            };
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            TextBlock preview = new TextBlock
            {
                Text = "現在の割り当て: " + FormatMask(currentMask, isSwitch) + "  (0x" + currentMask.ToString("X8") + ")",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(128, 213, 255)),
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            DockPanel.SetDock(preview, Dock.Top);
            root.Children.Add(preview);

            StackPanel bottom = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            DockPanel.SetDock(bottom, Dock.Bottom);

            bool outConfirmed = false;
            bool outOriginal = false;
            uint outMask = currentMask;

            Action updatePreview = () =>
            {
                uint m = 0u;
                foreach (CheckBox cb in boxes)
                {
                    if (cb.IsChecked == true) m |= (uint)cb.Tag;
                }
                outMask = m;
                preview.Text = "選択中: " + FormatMask(m, isSwitch) + "  (0x" + m.ToString("X8") + ")";
            };

            Button btnClassic = new Button { Content = "通常画面", Width = 80, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
            btnClassic.Click += (s, e) => { outOriginal = true; win.Close(); };

            Button btnClear = new Button { Content = "クリア", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
            btnClear.Click += (s, e) =>
            {
                foreach (CheckBox cb in boxes) cb.IsChecked = false;
                updatePreview();
            };

            Button btnCancel = new Button { Content = "キャンセル", Width = 86, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
            btnCancel.Click += (s, e) => { win.Close(); };

            Button btnOk = new Button
            {
                Content = "保存 (実機反映)",
                Width = 112,
                Height = 28,
                Background = new SolidColorBrush(Color.FromRgb(27, 126, 194)),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold
            };
            btnOk.Click += (s, e) =>
            {
                updatePreview();
                outConfirmed = true;
                win.Close();
            };

            bottom.Children.Add(btnClassic);
            bottom.Children.Add(btnClear);
            bottom.Children.Add(btnCancel);
            bottom.Children.Add(btnOk);
            root.Children.Add(bottom);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            int rows = (defs.Length + 1) / 2;
            for (int r = 0; r < rows; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            }

            for (int i = 0; i < defs.Length; i++)
            {
                ButtonDef d = defs[i];
                CheckBox cb = new CheckBox
                {
                    Content = d.Label,
                    Tag = d.Mask,
                    IsChecked = (currentMask & d.Mask) == d.Mask,
                    Foreground = Brushes.White,
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center
                };
                cb.Checked += (s, e) => updatePreview();
                cb.Unchecked += (s, e) => updatePreview();
                Grid.SetRow(cb, i % rows);
                Grid.SetColumn(cb, i / rows);
                grid.Children.Add(cb);
                boxes.Add(cb);
            }

            root.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            win.Content = root;
            win.ShowDialog();

            confirmed = outConfirmed;
            resultMask = outMask;
            useOriginalUi = outOriginal;
        }
    }
}
