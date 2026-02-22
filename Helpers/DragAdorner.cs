using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace RSSReader.Helpers
{
    public class DragAdorner : Adorner
    {
        private readonly UIElement _child;
        private Point _offset;

        public DragAdorner(UIElement adornedElement, UIElement child) : base(adornedElement)
        {
            _child = child;
            IsHitTestVisible = false;
            Opacity = 0.7;
        }

        public void UpdatePosition(Point position)
        {
            _offset = position;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var rect = new Rect(_offset, _child.RenderSize);
            // Use VisualBrush to paint the child element
            var brush = new VisualBrush(_child);
            drawingContext.DrawRectangle(brush, null, rect);
        }
    }
}
