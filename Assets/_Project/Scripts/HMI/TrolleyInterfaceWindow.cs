using System;
using System.Globalization;
using System.Collections.Generic;
using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Logic;
using IndustrialConveyor.Simulation.Movement;
using UnityEngine;

namespace IndustrialConveyor.Simulation.HMI
{
    /// <summary>Read-only IMGUI window that shows the PLC interface process images (%I and %Q) of every trolley.</summary>
    public sealed class TrolleyInterfaceWindow : MonoBehaviour
    {
        private const int WindowId = 638217;
        private const float RowHeight = 20f;

        private readonly List<Texture2D> styleTextures = new List<Texture2D>();
        private readonly List<TrolleyData> sortedTrolleys = new List<TrolleyData>();

        private TrolleySimulationManager simulationManager;
        private bool expanded;
        private bool showSpare;
        private string selectedTrolleyId;
        private Rect windowRect;
        private Vector2 selectorScroll;
        private Vector2 tagScroll;
        private GUIStyle windowStyle;
        private GUIStyle headingStyle;
        private GUIStyle statusStyle;
        private GUIStyle labelStyle;
        private GUIStyle valueStyle;
        private GUIStyle valueOnStyle;
        private GUIStyle valueOffStyle;
        private GUIStyle buttonStyle;
        private GUIStyle selectedButtonStyle;
        private GUIStyle fieldStyle;
        private string editBufferOwner;
        private string editBuffer;
        private bool editInvalid;
        private string parameterMessage;
        private string makeLiftTopInput;
        private string profileMessage;

        private void Awake()
        {
            simulationManager = GetComponent<TrolleySimulationManager>();
            if (simulationManager == null)
            {
                Debug.LogError($"{nameof(TrolleyInterfaceWindow)} requires {nameof(TrolleySimulationManager)} on the same GameObject.", this);
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            foreach (var texture in styleTextures)
            {
                if (texture == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(texture);
                else
                    DestroyImmediate(texture);
            }
        }

        private void OnGUI()
        {
            if (simulationManager == null)
                return;
            EnsureStyles();

            var previousColor = GUI.color;
            GUI.color = new Color(0.08f, 0.72f, 0.76f, 1f);
            if (GUI.Button(new Rect(Screen.width - 792f, 12f, 186f, 36f),
                    expanded ? "INTERFACE  [ - ]" : "INTERFACE  [ + ]", buttonStyle))
                expanded = !expanded;
            GUI.color = previousColor;

            if (!expanded)
                return;

            if (windowRect.width <= 0f)
            {
                var width = Mathf.Min(1600f, Screen.width - 24f);
                windowRect = new Rect(12f, 56f, width, Screen.height - 68f);
            }
            windowRect = GUI.Window(WindowId, windowRect, DrawWindow, GUIContent.none, windowStyle);
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("TROLLEY PLC INTERFACE", headingStyle);
            GUILayout.FlexibleSpace();
            showSpare = GUILayout.Toggle(showSpare, "SHOW SPARE", GUILayout.Width(110f));
            if (GUILayout.Button("COLLAPSE", buttonStyle, GUILayout.Width(82f), GUILayout.Height(28f)))
                expanded = false;
            GUILayout.EndHorizontal();
            GUILayout.Label($"EMS1>Master is read only; Master>EMS1 can be edited (type a value, Enter applies it)  |  " +
                            $"{TrolleyInterfaceLayout.ImageSizeBytes} B per direction, Siemens big-endian", statusStyle);
            GUILayout.Space(4f);

            var trolleys = simulationManager.Trolleys;
            if (trolleys.Count == 0)
            {
                GUILayout.Label("No trolleys.", labelStyle);
                GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 100f, 24f));
                return;
            }

            // Everything below the title scrolls together; there is no horizontal scroll, the content fits the window width.
            tagScroll = GUILayout.BeginScrollView(tagScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar,
                GUILayout.ExpandHeight(true));
            var selected = DrawSelector(trolleys);
            GUILayout.Space(4f);

            var interfaceData = selected.Interface;
            GUILayout.BeginHorizontal();
            interfaceData.ControlEnabled = GUILayout.Toggle(interfaceData.ControlEnabled,
                $"DRIVE {selected.TrolleyId} FROM INTERFACE", GUILayout.Width(250f));
            GUILayout.Label(interfaceData.ControlStatus, interfaceData.ControlEnabled ? labelStyle : statusStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label("Speeds in mm/s, positions and distances are barcode mm. DestPos = target, MaxSpeed = fast, MinSpeed = slow, " +
                            "SlApprDist = distance before the target from which it drives slow (fast before it, nothing in between), " +
                            "SetRamp = ms to change the speed by 1500 mm/s (smaller changes take proportionally less; 0 = the trolley type's own ramps; a ramp that is too long passes " +
                            "the target and the trolley does not turn back). " +
                            "No movement when DestPos is above LimSwSWFwd or below LimSwSWRev. The trolley drives backwards when " +
                            "the target is closer behind it.", statusStyle);
            GUILayout.Space(2f);
            DrawInternalSettings();
            DrawParameterButtons(selected);
            DrawLiftPanel(selected);
            GUILayout.Space(4f);

            var columnWidth = (ContentWidth - 12f) * 0.5f - 6f;
            GUILayout.BeginHorizontal();
            DrawBlock(TrolleyInterfaceLayout.EmsToMaster, selected.Interface.EmsToMaster, columnWidth, false);
            GUILayout.Space(12f);
            DrawBlock(TrolleyInterfaceLayout.MasterToEms, selected.Interface.MasterToEms, columnWidth, true);
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();

            GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 100f, 24f));
        }

        // The width inside the window's padding that is left for the content next to the vertical scrollbar.
        private float ContentWidth => windowRect.width - 20f - 26f;

        // Buttons wrap into rows, sorted by trolley number; the selection is kept by id so it survives trolleys being added or removed.
        private TrolleyData DrawSelector(IReadOnlyList<TrolleyData> source)
        {
            var trolleys = GetSortedTrolleys(source);
            TrolleyData selected = null;
            for (var index = 0; index < trolleys.Count; index++)
            {
                if (trolleys[index].TrolleyId == selectedTrolleyId)
                {
                    selected = trolleys[index];
                    break;
                }
            }
            if (selected == null)
            {
                selected = trolleys[0];
                selectedTrolleyId = selected.TrolleyId;
            }

            const float buttonWidth = 64f;
            var perRow = Mathf.Max(1, Mathf.FloorToInt((windowRect.width - 52f) / (buttonWidth + 4f)));
            var rowCount = (trolleys.Count + perRow - 1) / perRow;
            var height = Mathf.Min(rowCount, 3) * 28f + 4f;
            selectorScroll = GUILayout.BeginScrollView(selectorScroll, GUILayout.Height(height));
            for (var start = 0; start < trolleys.Count; start += perRow)
            {
                GUILayout.BeginHorizontal();
                for (var index = start; index < Mathf.Min(start + perRow, trolleys.Count); index++)
                {
                    var trolley = trolleys[index];
                    var isSelected = trolley.TrolleyId == selectedTrolleyId;
                    if (GUILayout.Button(trolley.TrolleyId, isSelected ? selectedButtonStyle : buttonStyle,
                            GUILayout.Width(buttonWidth), GUILayout.Height(24f)))
                    {
                        selectedTrolleyId = trolley.TrolleyId;
                        selected = trolley;
                        editBufferOwner = null;
                        GUI.FocusControl(null);
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            return selected;
        }

        // The order is recomputed on the Layout event only, so Layout and Repaint see the same buttons.
        private List<TrolleyData> GetSortedTrolleys(IReadOnlyList<TrolleyData> source)
        {
            if (Event.current.type == EventType.Layout || sortedTrolleys.Count != source.Count)
            {
                sortedTrolleys.Clear();
                for (var index = 0; index < source.Count; index++)
                    sortedTrolleys.Add(source[index]);
                sortedTrolleys.Sort(CompareById);
            }
            return sortedTrolleys;
        }

        private static int CompareById(TrolleyData left, TrolleyData right)
        {
            var byNumber = ParseNumber(left.TrolleyId).CompareTo(ParseNumber(right.TrolleyId));
            return byNumber != 0 ? byNumber : string.CompareOrdinal(left.TrolleyId, right.TrolleyId);
        }

        // "T-014" -> 14
        private static int ParseNumber(string trolleyId)
        {
            var number = 0;
            foreach (var character in trolleyId)
            {
                if (character >= '0' && character <= '9')
                    number = number * 10 + (character - '0');
            }
            return number;
        }

        private void DrawBlock(InterfaceBlock block, byte[] image, float width, bool editable)
        {
            GUILayout.BeginVertical(GUILayout.Width(width));
            GUILayout.Label(block.Title, headingStyle);
            GUILayout.Label($"{block.UdtName}  |  %{block.Area}0.0 - %{block.Area}B{TrolleyInterfaceLayout.ImageSizeBytes - 1}",
                statusStyle);

            var valueWidth = Mathf.Max(90f, width - 190f - 56f - 72f - 28f);
            foreach (var tag in block.Tags)
            {
                if (tag.IsSpare && !showSpare)
                    continue;

                GUILayout.BeginHorizontal(GUILayout.Height(RowHeight));
                GUILayout.Label(tag.Name, labelStyle, GUILayout.Width(190f));
                GUILayout.Label(tag.TypeName, statusStyle, GUILayout.Width(56f));
                GUILayout.Label(tag.GetAddress(block.Area), statusStyle, GUILayout.Width(72f));
                if (editable && tag.Type != InterfaceTagType.Bytes)
                    DrawEditor(tag, image, valueWidth);
                else
                    GUILayout.Label(tag.FormatValue(image), GetValueStyle(tag, image), GUILayout.Width(valueWidth));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        // Bits toggle on click; numbers are typed. The typed text is only kept as text while the field has focus: Enter writes it
        // to the image (an invalid value stays in the field in red), leaving the field without Enter discards it.
        private void DrawEditor(InterfaceTag tag, byte[] image, float width)
        {
            if (tag.Type == InterfaceTagType.Bool)
            {
                var isOn = tag.ReadBool(image);
                if (GUILayout.Button(isOn ? "1" : "0", buttonStyle, GUILayout.Width(44f), GUILayout.Height(RowHeight - 2f)))
                    tag.WriteBool(image, !isOn);
                return;
            }

            DrawEntryField("InterfaceTag_" + tag.Name, tag.FormatValue(image), width, text => tag.TryWriteText(image, text));
        }

        // A text field that applies its value only on Enter: the typed text lives in a buffer while the field has focus, an invalid
        // value stays in the field in red, and leaving the field without Enter discards the text.
        private void DrawEntryField(string controlName, string currentText, float width, Func<string, bool> tryApply)
        {
            var focused = GUI.GetNameOfFocusedControl() == controlName;
            if (!focused && editBufferOwner == controlName)
            {
                editBufferOwner = null;
                editInvalid = false;
            }

            var current = Event.current;
            var enterPressed = focused && current.type == EventType.KeyDown &&
                               (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter);
            if (enterPressed)
            {
                current.Use();
                if (editBufferOwner != controlName)
                {
                    GUI.FocusControl(null);
                }
                else if (tryApply(editBuffer))
                {
                    editBufferOwner = null;
                    editInvalid = false;
                    GUI.FocusControl(null);
                }
                else
                {
                    editInvalid = true;
                }
            }

            GUI.SetNextControlName(controlName);
            var typing = focused && editBufferOwner == controlName;
            var shown = typing ? editBuffer : currentText;
            var previousColor = GUI.color;
            if (typing && editInvalid)
                GUI.color = new Color(1f, 0.5f, 0.45f);
            var edited = GUILayout.TextField(shown, fieldStyle, GUILayout.Width(width));
            GUI.color = previousColor;
            if (edited == shown)
                return;

            editBufferOwner = controlName;
            editBuffer = edited;
            editInvalid = false;
        }

        // Copies the master to EMS parameters (the red-marked editable column) between trolleys and keeps the startup set.
        private void DrawParameterButtons(TrolleyData selected)
        {
            var store = simulationManager.Parameters;
            var image = selected.Interface.MasterToEms;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("REMEMBER PARAMETERS", buttonStyle, GUILayout.Width(190f), GUILayout.Height(26f)))
            {
                store.Remember(image, selected.TrolleyId);
                parameterMessage = $"Remembered the parameters of {selected.TrolleyId}.";
            }

            var previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && store.HasRemembered;
            if (GUILayout.Button("LOAD PARAMETERS", buttonStyle, GUILayout.Width(170f), GUILayout.Height(26f)) &&
                store.TryLoadRemembered(image))
            {
                editBufferOwner = null;
                GUI.FocusControl(null);
                parameterMessage = $"Loaded the parameters of {store.RememberedFrom} into {selected.TrolleyId}.";
            }
            GUI.enabled = previousEnabled;

            if (GUILayout.Button("SAVE AS STARTUP VALUES", buttonStyle, GUILayout.Width(210f), GUILayout.Height(26f)))
            {
                store.SaveStartup(image);
                parameterMessage = $"Saved the parameters of {selected.TrolleyId} as startup values: every trolley gets them when " +
                                   "the program starts and when it is added.";
            }

            GUI.enabled = previousEnabled && store.HasStartup;
            if (GUILayout.Button("CLEAR STARTUP VALUES", buttonStyle, GUILayout.Width(190f), GUILayout.Height(26f)))
            {
                store.ClearStartup();
                parameterMessage = "Startup values cleared: new trolleys start with zeros.";
            }
            GUI.enabled = previousEnabled;
            GUILayout.EndHorizontal();

            var state = store.HasRemembered ? $"Remembered: parameters of {store.RememberedFrom}.  " : "Nothing remembered.  ";
            state += store.HasStartup ? "Startup values saved." : "No startup values.";
            GUILayout.Label(string.IsNullOrEmpty(parameterMessage) ? state : parameterMessage + "  |  " + state, statusStyle);
        }

        // The platform of the selected lifting trolley (switch, DOWN / UP / STOP) and the height profile, which is common to all
        // lifting trolleys: when a trolley that drives from the height profile reads the barcode of a row, its platform drives to the
        // height of that row at the speed of that row. An empty barcode switches a row off.
        private void DrawLiftPanel(TrolleyData selected)
        {
            var lift = selected.Lift;
            var profile = simulationManager.HeightProfile;
            GUILayout.Space(4f);

            if (lift != null)
            {
                GUILayout.BeginHorizontal();
                lift.UseHeightProfile = GUILayout.Toggle(lift.UseHeightProfile, $"DRIVE {selected.TrolleyId} FROM HEIGHT PROFILE",
                    GUILayout.Width(290f));
                GUILayout.Label($"HEIGHT {lift.PositionMillimeters:F0} mm  (top {lift.TopMillimeters} mm)", labelStyle, GUILayout.Width(230f));
                GUILayout.Label(lift.UseHeightProfile ? lift.Status : "HEIGHT PROFILE OFF: platform held at the top",
                    lift.IsMoving ? valueOnStyle : statusStyle);
                GUILayout.EndHorizontal();

                var previousEnabled = GUI.enabled;
                GUI.enabled = previousEnabled && lift.UseHeightProfile;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("DOWN", buttonStyle, GUILayout.Width(80f), GUILayout.Height(26f)))
                    lift.Down(profile.ManualSpeedMillimetersPerSecond);
                if (GUILayout.Button("UP", buttonStyle, GUILayout.Width(80f), GUILayout.Height(26f)))
                    lift.Up(profile.ManualSpeedMillimetersPerSecond);
                if (GUILayout.Button("STOP", buttonStyle, GUILayout.Width(80f), GUILayout.Height(26f)))
                    lift.Stop();
                GUI.enabled = previousEnabled;
                GUILayout.Label("DOWN / UP / STOP work only while the trolley drives from the height profile.", statusStyle);
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{selected.TrolleyId} is an ordinary trolley (no platform).", statusStyle, GUILayout.Width(250f));
                GUILayout.Label("TOP LIMIT mm", labelStyle, GUILayout.Width(90f));
                makeLiftTopInput = GUILayout.TextField(makeLiftTopInput ?? "4300", fieldStyle, GUILayout.Width(70f));
                if (GUILayout.Button("MAKE LIFTING TROLLEY", buttonStyle, GUILayout.Width(190f), GUILayout.Height(26f)))
                {
                    if (int.TryParse(makeLiftTopInput.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var top) &&
                        top >= 1 && top <= TrolleyLift.MaximumTopMillimeters)
                        selected.Lift = new TrolleyLift(top);
                    else
                        makeLiftTopInput = "4300";
                }
                GUILayout.Label("then the switch DRIVE FROM HEIGHT PROFILE appears here", statusStyle);
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("HEIGHT PROFILE (all lifting trolleys)", headingStyle, GUILayout.Width(330f));
            GUILayout.Label("DOWN/UP SPEED mm/s", labelStyle, GUILayout.Width(150f));
            DrawEntryField("Lift_Profile_Manual", profile.ManualSpeedMillimetersPerSecond.ToString(CultureInfo.InvariantCulture),
                70f, text => TryParseSpeed(text, out var speed) && Assign(() => profile.ManualSpeedMillimetersPerSecond = speed));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("SAVE HEIGHT PROFILE", buttonStyle, GUILayout.Width(200f), GUILayout.Height(26f)))
            {
                profile.Save();
                profileMessage = "Height profile saved: it is loaded again when the program starts.";
            }
            var profileEnabled = GUI.enabled;
            GUI.enabled = profileEnabled && profile.HasSaved;
            if (GUILayout.Button("LOAD SAVED PROFILE", buttonStyle, GUILayout.Width(190f), GUILayout.Height(26f)))
            {
                editBufferOwner = null;
                GUI.FocusControl(null);
                profileMessage = profile.Load() ? "Saved height profile loaded." : "The saved height profile is not valid.";
            }
            if (GUILayout.Button("CLEAR SAVED PROFILE", buttonStyle, GUILayout.Width(190f), GUILayout.Height(26f)))
            {
                profile.ClearSaved();
                profileMessage = "Saved height profile removed (the table in use stays as it is).";
            }
            GUI.enabled = profileEnabled;
            GUILayout.Label(string.IsNullOrEmpty(profileMessage)
                ? (profile.HasSaved ? "A height profile is saved." : "No height profile saved.")
                : profileMessage, statusStyle);
            GUILayout.EndHorizontal();

            GUILayout.Label("When a trolley that drives from the height profile reads BARCODE (passing it, either direction) its platform " +
                            "drives to HEIGHT mm (0 = down) at SPEED mm/s. Leave BARCODE empty to switch a row off. Enter applies a value. " +
                            "A trolley that does not drive from the height profile is never lowered.", statusStyle);
            var half = (TrolleyLift.StepCount + 1) / 2;
            GUILayout.BeginHorizontal();
            for (var column = 0; column < 2; column++)
            {
                GUILayout.BeginVertical(GUILayout.Width(ContentWidth * 0.5f - 6f));
                GUILayout.BeginHorizontal();
                GUILayout.Label("#", statusStyle, GUILayout.Width(22f));
                GUILayout.Label("BARCODE", statusStyle, GUILayout.Width(96f));
                GUILayout.Label("HEIGHT mm", statusStyle, GUILayout.Width(86f));
                GUILayout.Label("SPEED mm/s", statusStyle, GUILayout.Width(86f));
                GUILayout.EndHorizontal();
                for (var row = column * half; row < Mathf.Min((column + 1) * half, TrolleyLift.StepCount); row++)
                    DrawLiftRow(profile, row);
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
        }

        private void DrawLiftRow(LiftHeightProfile profile, int row)
        {
            var step = profile.Steps[row];
            var name = $"Lift_Profile_{row}_";
            GUILayout.BeginHorizontal(GUILayout.Height(RowHeight));
            GUILayout.Label((row + 1).ToString(CultureInfo.InvariantCulture), labelStyle, GUILayout.Width(22f));
            DrawEntryField(name + "Barcode", step.IsActive ? step.Barcode.ToString(CultureInfo.InvariantCulture) : string.Empty, 90f, text =>
            {
                text = text.Trim();
                if (text.Length == 0)
                    return Assign(() => step.Barcode = -1);
                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var barcode) && barcode >= 0 &&
                       Assign(() => step.Barcode = barcode);
            });
            GUILayout.Space(6f);
            DrawEntryField(name + "Height", step.HeightMillimeters.ToString(CultureInfo.InvariantCulture), 80f, text =>
                int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var height) && height >= 0 &&
                height <= TrolleyLift.MaximumTopMillimeters && Assign(() => step.HeightMillimeters = height));
            GUILayout.Space(6f);
            DrawEntryField(name + "Speed", step.SpeedMillimetersPerSecond.ToString(CultureInfo.InvariantCulture), 80f, text =>
                TryParseSpeed(text, out var speed) && Assign(() => step.SpeedMillimetersPerSecond = speed));
            GUILayout.EndHorizontal();
        }

        private static bool TryParseSpeed(string text, out int speed)
        {
            return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out speed) && speed >= 1 &&
                   speed <= TrolleyLift.MaximumSpeedMillimetersPerSecond;
        }

        private static bool Assign(Action assignment)
        {
            assignment();
            return true;
        }

        // Settings of the trolley logic that are not part of the PLC interface; common to every trolley.
        private void DrawInternalSettings()
        {
            var settings = simulationManager.InternalSettings;
            GUILayout.BeginHorizontal();
            GUILayout.Label("INTERNAL SETTINGS (all trolleys)", headingStyle, GUILayout.Width(290f));
            GUILayout.Label("OK WINDOW mm", labelStyle, GUILayout.Width(110f));
            DrawEntryField("InternalSetting_OkWindow", settings.OkWindowMillimeters.ToString(CultureInfo.InvariantCulture), 70f, text =>
            {
                if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var millimeters) ||
                    millimeters < 0 || millimeters > TrolleyInternalSettings.MaximumOkWindowMillimeters)
                    return false;
                settings.OkWindowMillimeters = millimeters;
                settings.Save();
                return true;
            });
            GUILayout.Label($"in-position window: the trolley stops when it is this close to DestPos (0-" +
                            $"{TrolleyInternalSettings.MaximumOkWindowMillimeters}, Enter applies)", statusStyle);
            GUILayout.EndHorizontal();
        }
        private GUIStyle GetValueStyle(InterfaceTag tag, byte[] image)
        {
            if (tag.Type != InterfaceTagType.Bool)
                return valueStyle;
            return tag.ReadBool(image) ? valueOnStyle : valueOffStyle;
        }

        private void EnsureStyles()
        {
            // After a script reload in Play Mode older styles can survive while newly added ones are null.
            if (windowStyle != null && headingStyle != null && statusStyle != null && labelStyle != null &&
                valueStyle != null && valueOnStyle != null && valueOffStyle != null && buttonStyle != null &&
                selectedButtonStyle != null && fieldStyle != null)
                return;

            windowStyle = new GUIStyle(GUI.skin.window)
            {
                padding = new RectOffset(10, 10, 10, 10)
            };
            SetBackgrounds(windowStyle, CreateSolidTexture(new Color(0.035f, 0.055f, 0.065f, 1f)));
            headingStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            headingStyle.normal.textColor = new Color(0.36f, 0.9f, 0.9f);
            statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft
            };
            statusStyle.normal.textColor = new Color(0.57f, 0.75f, 0.77f);
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft
            };
            labelStyle.normal.textColor = Color.white;
            valueStyle = new GUIStyle(labelStyle)
            {
                alignment = TextAnchor.MiddleRight
            };
            valueOnStyle = new GUIStyle(valueStyle)
            {
                fontStyle = FontStyle.Bold
            };
            valueOnStyle.normal.textColor = new Color(0.45f, 0.95f, 0.55f);
            valueOffStyle = new GUIStyle(valueStyle);
            valueOffStyle.normal.textColor = new Color(0.5f, 0.58f, 0.6f);
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            SetBackgrounds(buttonStyle,
                CreateSolidTexture(new Color(0.08f, 0.28f, 0.3f, 1f)),
                CreateSolidTexture(new Color(0.1f, 0.42f, 0.44f, 1f)),
                CreateSolidTexture(new Color(0.05f, 0.56f, 0.58f, 1f)));
            buttonStyle.normal.textColor = Color.white;
            buttonStyle.hover.textColor = Color.white;
            buttonStyle.active.textColor = Color.white;
            selectedButtonStyle = new GUIStyle(buttonStyle);
            SetBackgrounds(selectedButtonStyle, CreateSolidTexture(new Color(0.05f, 0.56f, 0.58f, 1f)));
            selectedButtonStyle.normal.textColor = Color.white;
            selectedButtonStyle.hover.textColor = Color.white;
            selectedButtonStyle.active.textColor = Color.white;
            fieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight
            };
            SetBackgrounds(fieldStyle, CreateSolidTexture(new Color(0.025f, 0.035f, 0.04f, 1f)));
            fieldStyle.normal.textColor = Color.white;
            fieldStyle.focused.textColor = Color.white;
        }

        private Texture2D CreateSolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            styleTextures.Add(texture);
            return texture;
        }

        private static void SetBackgrounds(GUIStyle style, Texture2D normal, Texture2D hover = null, Texture2D active = null)
        {
            hover = hover != null ? hover : normal;
            active = active != null ? active : hover;
            style.normal.background = normal;
            style.hover.background = hover;
            style.active.background = active;
            style.focused.background = hover;
            style.onNormal.background = normal;
            style.onHover.background = hover;
            style.onActive.background = active;
            style.onFocused.background = hover;
        }
    }
}
