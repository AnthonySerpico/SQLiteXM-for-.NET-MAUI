using System.Reflection;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace QueryGalleryDemo.Platforms.Windows;

public sealed class VersionLinkLabelHandler : LabelHandler
{
    private static readonly InputSystemCursor HandCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    private static readonly PropertyInfo ProtectedCursorProperty =
        typeof(UIElement).GetProperty("ProtectedCursor", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("The Windows UIElement cursor property is unavailable.");

    protected override void ConnectHandler(TextBlock platformView)
    {
        base.ConnectHandler(platformView);
        ProtectedCursorProperty.SetValue(platformView, HandCursor);
    }
}
