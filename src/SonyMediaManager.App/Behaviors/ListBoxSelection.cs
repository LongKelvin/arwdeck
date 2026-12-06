using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace SonyMediaManager.Behaviors;

/// <summary>
/// Attaches a <see cref="ISelectionModel"/> to a multi-select ListBox: ListBox.SelectedItems can't be bound, and
/// binding IsSelected per item breaks with virtualization. Requested selections are applied as one batch
/// (one model update instead of one per item).
/// </summary>
public static class ListBoxSelection
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.RegisterAttached(
        "Model", typeof(ISelectionModel), typeof(ListBoxSelection), new PropertyMetadata(null, OnModelChanged));

    public static ISelectionModel? GetModel(DependencyObject d) => (ISelectionModel?)d.GetValue(ModelProperty);
    public static void SetModel(DependencyObject d, ISelectionModel? value) => d.SetValue(ModelProperty, value);

    static readonly DependencyProperty LinkProperty = DependencyProperty.RegisterAttached("Link", typeof(Link), typeof(ListBoxSelection));

    static void OnModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListBox lb) return;
        (lb.GetValue(LinkProperty) as Link)?.Detach();
        lb.SetValue(LinkProperty, e.NewValue is ISelectionModel m ? new Link(lb, m) : null);
    }

    sealed class Link
    {
        readonly ListBox _lb;
        readonly ISelectionModel _model;
        bool _applying;

        public Link(ListBox lb, ISelectionModel model)
        {
            _lb = lb; _model = model;
            lb.SelectionChanged += OnSelectionChanged;
            model.SelectRequested += Apply;
        }

        public void Detach()
        {
            _lb.SelectionChanged -= OnSelectionChanged;
            _model.SelectRequested -= Apply;
        }

        void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_applying && ReferenceEquals(e.OriginalSource, _lb)) _model.Update(_lb.SelectedItems.Cast<object>());
        }

        void Apply(IReadOnlyCollection<object>? items)
        {
            _applying = true;
            try
            {
                if (items == null) _lb.SelectAll();
                else
                {
                    _lb.UnselectAll();
                    foreach (var i in items) _lb.SelectedItems.Add(i);
                }
            }
            finally { _applying = false; }
            _model.Update(_lb.SelectedItems.Cast<object>());
        }
    }
}
