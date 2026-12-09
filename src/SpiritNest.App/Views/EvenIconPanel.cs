using System.Windows;
using System.Windows.Controls;

namespace SpiritNest.Views;

/// <summary>Lays icons in even rows and centers each row.</summary>
public class EvenIconPanel : Panel
{
    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
        nameof(MaxColumns), typeof(int), typeof(EvenIconPanel),
        new FrameworkPropertyMetadata(6, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty SlotWidthProperty = DependencyProperty.Register(
        nameof(SlotWidth), typeof(double), typeof(EvenIconPanel),
        new FrameworkPropertyMetadata(64d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty RowHeightProperty = DependencyProperty.Register(
        nameof(RowHeight), typeof(double), typeof(EvenIconPanel),
        new FrameworkPropertyMetadata(72d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public int MaxColumns
    {
        get => (int)GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    public double SlotWidth
    {
        get => (double)GetValue(SlotWidthProperty);
        set => SetValue(SlotWidthProperty, value);
    }

    public double RowHeight
    {
        get => (double)GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var slot = SlotWidth > 1 ? SlotWidth : 64;
        var rowH = RowHeight > 1 ? RowHeight : 72;
        var counts = IconRowLayout.Split(InternalChildren.Count, MaxColumns);
        foreach (UIElement child in InternalChildren)
            child.Measure(new Size(slot, rowH));
        var widest = counts.Length == 0 ? 0 : counts.Max();
        return new Size(widest * slot, counts.Length * rowH);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var slot = SlotWidth > 1 ? SlotWidth : 64;
        var rowH = RowHeight > 1 ? RowHeight : 72;
        var counts = IconRowLayout.Split(InternalChildren.Count, MaxColumns);
        var y = 0d;
        var index = 0;
        foreach (var n in counts)
        {
            var x = Math.Max(0, (finalSize.Width - n * slot) / 2);
            for (var i = 0; i < n && index < InternalChildren.Count; i++, index++)
            {
                InternalChildren[index].Arrange(new Rect(x, y, slot, rowH));
                x += slot;
            }
            y += rowH;
        }
        return new Size(finalSize.Width, y);
    }
}
