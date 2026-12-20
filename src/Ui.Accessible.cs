namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // What a screen reader sees of a control LogVice paints itself: its role, state and value, and for a row of
    // choices (tabs, segments, settings subjects, themes) each choice as an item that can be selected.
    public sealed class PaintedAccessible : Control.ControlAccessibleObject
    {
        readonly Control owner;
        readonly AccessibleRole role;
        public Func<AccessibleStates> States;
        public Func<string> ValueText;
        public MethodInvoker Act;
        public string ActName = "Press";
        public Func<int> Count;
        public Func<int, string> ItemName;
        public Func<int, Rectangle> ItemBounds;
        public Func<int, bool> ItemSelected;
        public Action<int> Pick;
        public AccessibleRole ItemRole = AccessibleRole.ListItem;
        // The item the arrow keys are on, when that is not the selected one (null: the selected item has the focus).
        public Func<int> FocusedItem;

        public PaintedAccessible(Control owner, AccessibleRole role) : base(owner)
        {
            this.owner = owner;
            this.role = role;
        }

        public override AccessibleRole Role
        {
            get { return owner.AccessibleRole != AccessibleRole.Default ? owner.AccessibleRole : role; }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates s = base.State;
                try { if (States != null) s |= States(); }
                catch (Exception) { }
                return s;
            }
        }

        public override string Value
        {
            get
            {
                try { if (ValueText != null) return ValueText(); }
                catch (Exception) { }
                return base.Value;
            }
            set { base.Value = value; }
        }

        public override string DefaultAction
        {
            get { return Act != null ? ActName : base.DefaultAction; }
        }

        public override void DoDefaultAction()
        {
            if (Act != null) Safe.Run(delegate { Act(); });
            else base.DoDefaultAction();
        }

        int Items
        {
            get
            {
                try { return Count != null ? Count() : -1; }
                catch (Exception) { return 0; }
            }
        }

        bool HasFocus(int i, bool on)
        {
            if (FocusedItem == null) return on;
            try { return FocusedItem() == i; }
            catch (Exception) { return on; }
        }

        public override AccessibleObject GetFocused()
        {
            if (FocusedItem == null || !owner.Focused) return base.GetFocused();
            int i;
            try { i = FocusedItem(); }
            catch (Exception) { return base.GetFocused(); }
            return i >= 0 && i < Items ? new Item(this, i) : base.GetFocused();
        }

        public override int GetChildCount()
        {
            return Count != null ? Items : base.GetChildCount();
        }

        public override AccessibleObject GetChild(int index)
        {
            if (Count == null) return base.GetChild(index);
            return index >= 0 && index < Items ? new Item(this, index) : null;
        }

        sealed class Item : AccessibleObject
        {
            readonly PaintedAccessible list;
            readonly int i;

            public Item(PaintedAccessible list, int i)
            {
                this.list = list;
                this.i = i;
            }

            bool On
            {
                get
                {
                    try { return list.ItemSelected != null && list.ItemSelected(i); }
                    catch (Exception) { return false; }
                }
            }

            public override string Name
            {
                get
                {
                    try { return list.ItemName != null ? list.ItemName(i) : ""; }
                    catch (Exception) { return ""; }
                }
                set { }
            }

            public override AccessibleRole Role { get { return list.ItemRole; } }
            public override AccessibleObject Parent { get { return list; } }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates s = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (On) s |= list.ItemRole == AccessibleRole.RadioButton || list.ItemRole == AccessibleRole.CheckButton ? AccessibleStates.Checked : AccessibleStates.Selected;
                    if (list.owner.Focused && list.HasFocus(i, On)) s |= AccessibleStates.Focused;
                    return s;
                }
            }

            public override Rectangle Bounds
            {
                get
                {
                    try { return list.ItemBounds != null && list.owner.IsHandleCreated ? list.owner.RectangleToScreen(list.ItemBounds(i)) : Rectangle.Empty; }
                    catch (Exception) { return Rectangle.Empty; }
                }
            }

            public override string DefaultAction { get { return "Select"; } }

            public override void DoDefaultAction()
            {
                if (list.Pick != null) Safe.Run(delegate { list.Pick(i); });
            }

            public override void Select(AccessibleSelection flags)
            {
                if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) DoDefaultAction();
                if ((flags & AccessibleSelection.TakeFocus) != 0) list.owner.Focus();
            }
        }
    }
}
