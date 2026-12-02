using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using UI;

namespace PinnedRelicsMod
{
    internal sealed class RelicOverlay : IDisposable
    {
        private sealed class Slot
        {
            internal UICom_PlayerInfo Info;
            internal GComponent Row;
            internal readonly GameRelicIcon[] Icons;
            internal Slot(int count)
            {
                Icons = new GameRelicIcon[count];
            }
            internal long PlayerId;
            internal bool ReportedShown;
        }

        private readonly Slot[] _slots = new Slot[4];
        private readonly List<GComponent> _search = new List<GComponent>();
        private UIBattleInfoPanel _panel;
        private float _nextSearch;
        private bool _cleared;
        private RelicIcon[] _selection;
        private bool[] _owned;
        internal Action<string> OnShown;


        internal void Tick(float now, Settings settings)
        {
            if (!ReferenceEquals(_selection, settings.Selection))
            {
                Reset();
                _selection = settings.Selection;
                _owned = new bool[_selection.Length];
            }
            if (!settings.Enabled) { HideAll(); return; }
            if (_panel == null || _panel.isDisposed || _panel.parent == null)
            {
                if (now < _nextSearch) return;
                _nextSearch = now + 1;
                Reset();
                _panel = FindPanel();
            }
            var players = _panel?.com_BattlePlayer;
            var container = players?.com_Container;
            if (container == null || !Visible(_panel) || !Visible(players)) { HideAll(); return; }
            RefreshSlot(0, container.com_Player_1, settings);
            RefreshSlot(1, container.com_Player_2, settings);
            RefreshSlot(2, container.com_Player_3, settings);
            RefreshSlot(3, container.com_Player_4, settings);
        }

        private void RefreshSlot(int index, UIBattleInfo_Button_PlayerInfo button, Settings settings)
        {
            var player = button?.PlayerData;
            var info = button?.com_player as UICom_PlayerInfo;
            var gold = info?.txt_Gold;
            if (player?.player == null || player.player.Id == 0 || gold == null || gold.isDisposed ||
                !Visible(button) || !Visible(info) || !Visible(gold))
            {
                Hide(index);
                return;
            }

            // Same public inventory used by the game's own relic information window.
            int count = RelicCatalog.FillOwned(_selection, player.GetRelicIds(), _owned);
            if (count == 0) { Hide(index); return; }
            var slot = _slots[index];
            if (slot == null || slot.Row.isDisposed || slot.Row.parent != info ||
                !ReferenceEquals(slot.Info, info) || slot.PlayerId != player.player.Id)
            {
                Remove(index);
                slot = new Slot(_selection.Length) { Info = info, PlayerId = player.player.Id,
                    Row = new GComponent { name = "PinnedRelicsMod.Row", touchable = false, sortingOrder = 100 } };
                _slots[index] = slot;
                info.AddChild(slot.Row);
            }

            // The anchor's local coordinates are converted into its actual owner.
            // No 1920x1080 screen offsets: rows inherit avatar motion and UI scaling.
            var anchor = info.GlobalToLocal(gold.LocalToGlobal(new UnityEngine.Vector2(0, gold.height)));
            float x = Math.Max(0, anchor.x + settings.X);
            float y = anchor.y + settings.Y;
            float available = Math.Max(0, info.width - x - 4);
            float scale = RelicCatalog.FitScale(count, settings.Size, settings.Gap, available);
            slot.Row.SetXY(x, y);
            slot.Row.SetScale(scale, scale);
            slot.Row.SetSize(count * settings.Size + (count - 1) * settings.Gap, settings.Size);

            // Read live values only when an owned pinned relic actually has a condition.
            var state = RelicState.Unknown;
            if (settings.GrayInactive)
                for (int i = 0; i < _selection.Length; i++)
                    if (_owned[i] && RelicConditions.IsConditional(_selection[i].Id))
                    {
                        // A missing field fails when ReadState is compiled, i.e. at this call:
                        // fall back to "active" instead of hiding the whole row.
                        try { state = ReadState(player); } catch { state = RelicState.Unknown; }
                        break;
                    }

            int column = 0;
            bool loaded = true;
            for (int i = 0; i < _selection.Length; i++)
            {
                bool owned = _owned[i];
                if (!owned) { if (slot.Icons[i] != null) slot.Icons[i].View.visible = false; continue; }
                EnsureIcon(slot, i);
                slot.Icons[i].View.visible = true;
                slot.Icons[i].View.SetXY(column++ * (settings.Size + settings.Gap), 0);
                slot.Icons[i].Layout(settings.Size);
                slot.Icons[i].SetActive(!settings.GrayInactive || RelicConditions.IsActive(_selection[i].Id, state));
                if (!slot.Icons[i].IsLoaded) loaded = false;
            }
            slot.Row.visible = scale > 0;
            if (slot.Row.visible && loaded && !slot.ReportedShown)
            {
                slot.ReportedShown = true;
                OnShown?.Invoke("玩家栏 " + (index + 1) + " 已创建并显示 " + count + " 个持有筹码图标（游戏原生资源）。");
            }
            _cleared = false;
        }

        /// <summary>
        /// Client-synced values: the same BattleProperty counters the game's own HUD updates from
        /// S2C changes. Each read is isolated so one renamed field only disables its own conditions.
        /// </summary>
        private static RelicState ReadState(BattlePlayerData player)
        {
            var s = RelicState.Unknown;
            var p = player.Property;
            if (p == null) return s;
            try { s.Hp = p.HP.Value; s.MaxHp = p.maxHP; } catch { s.Hp = -1; s.MaxHp = -1; }
            try { s.Gold = p.gold.Value; } catch { }
            try { s.Salary = p.SalaryCount.property.Value; } catch { }
            try { s.Energy = p.EnergyNum.property.Value; } catch { }
            try { s.Crime = p.CrimeNum.property.Value; } catch { }
            return s;
        }

        private void EnsureIcon(Slot slot, int index)
        {
            if (slot.Icons[index] != null && !slot.Icons[index].View.isDisposed) return;
            var icon = new GameRelicIcon(_selection[index].Id, _selection[index].Name);
            try { slot.Row.AddChild(icon.View); }
            catch { icon.Dispose(); throw; }
            slot.Icons[index] = icon;
        }

        private UIBattleInfoPanel FindPanel()
        {
            _search.Clear();
            var root = GRoot.inst;
            if (root == null) return null;
            _search.Add(root);
            int visited = 0;
            while (_search.Count > 0 && visited++ < 4096)
            {
                int last = _search.Count - 1;
                var node = _search[last];
                _search.RemoveAt(last);
                if (node == null || node.isDisposed) continue;
                var panel = node as UIBattleInfoPanel;
                if (panel != null) { _search.Clear(); return panel; }
                int remaining = 4096 - visited - _search.Count;
                for (int i = node.numChildren - 1; i >= 0 && remaining-- > 0; i--)
                {
                    var child = node.GetChildAt(i) as GComponent;
                    if (child != null) _search.Add(child);
                }
            }
            _search.Clear();
            return null;
        }

        private readonly RelicTooltip _tooltip = new RelicTooltip();

        /// <summary>Polled faster than Tick: while the mouse is over an icon, a window fixed under that icon shows its name, plus a note when it is grey.</summary>
        internal void Hover(float now, bool enabled)
        {
            GameRelicIcon hit = null;
            UnityEngine.Vector2 mouse;
            if (enabled && RelicTooltip.TryMouse(out mouse)) hit = HitTest(mouse);
            _tooltip.Update(hit?.View, hit == null ? null : TipText(hit), hit == null ? null : TipFont());
        }

        internal void HideTooltip() { _tooltip.Hide(); }

        /// <summary>The HUD's own Chinese text format, as ToysBadgeMod uses for its tooltip.</summary>
        private TextFormat TipFont()
        {
            try { if (_panel != null && !_panel.isDisposed && _panel.txt_BuffTitle != null) return _panel.txt_BuffTitle.textFormat; } catch { }
            try
            {
                for (int s = 0; s < _slots.Length; s++)
                    if (_slots[s]?.Info?.txt_PlayerName != null) return _slots[s].Info.txt_PlayerName.textFormat;
            }
            catch { }
            return null;
        }

        internal static string TipText(GameRelicIcon icon)
        {
            string text = "[b]" + icon.Name + "[/b]";
            return icon.IsGray ? text + "\n[color=#FF9C8C]未满足生效条件[/color]" : text;
        }

        private GameRelicIcon HitTest(UnityEngine.Vector2 mouse)
        {
            for (int s = 0; s < _slots.Length; s++)
            {
                var slot = _slots[s];
                if (slot == null || slot.Row.isDisposed || !Visible(slot.Row)) continue;
                for (int i = 0; i < slot.Icons.Length; i++)
                {
                    var icon = slot.Icons[i];
                    if (icon == null || icon.View.isDisposed || !icon.View.visible) continue;
                    // GlobalToLocal includes the row's fit-to-width scale and the avatar's motion.
                    var p = icon.View.GlobalToLocal(mouse);
                    // 2 px of slack like ToysBadgeMod, so the edge of a small icon does not flicker.
                    if (p.x >= -2f && p.y >= -2f && p.x <= icon.View.width + 2f && p.y <= icon.View.height + 2f) return icon;
                }
            }
            return null;
        }

        private static bool Visible(GObject obj)
        {
            // Also checks an avatar reparented to the target-selection container.
            int depth = 0;
            for (var current = obj; current != null && depth++ < 32; current = current.parent)
                if (current.isDisposed || !current.visible || current.scaleX == 0 || current.scaleY == 0) return false;
            return obj != null && obj.parent != null;
        }

        internal void HideAll()
        {
            if (_cleared) return;
            for (int i = 0; i < _slots.Length; i++) Hide(i);
            _cleared = true;
        }

        private void Hide(int index)
        {
            var row = _slots[index]?.Row;
            if (row != null && !row.isDisposed) row.visible = false;
        }

        private void Remove(int index)
        {
            var slot = _slots[index];
            _slots[index] = null;
            if (slot != null && !slot.Row.isDisposed) slot.Row.Dispose();
        }

        internal void Reset()
        {
            for (int i = 0; i < _slots.Length; i++) Remove(i);
            _panel = null;
            _cleared = false;
        }

        public void Dispose() { Reset(); _tooltip.Dispose(); }
    }
}
