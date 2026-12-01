using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PipingAgent.UI
{
    /// <summary>
    /// Bảng màu, phông chữ và ControlTemplate bo góc 6px dùng chung theo IsoAgent 3D Design System (Light Mode).
    /// </summary>
    internal static class UiTheme
    {
        public static readonly Brush PrimaryCobaltBrush = FreezeBrush(0, 78, 139);       // #004E8B
        public static readonly Brush PrimaryHoverBrush = FreezeBrush(0, 102, 179);       // #0066B3
        public static readonly Brush TertiaryAmberBrush = FreezeBrush(124, 57, 0);       // #7C3900
        public static readonly Brush SuccessBrush = FreezeBrush(21, 108, 54);            // #156C36
        public static readonly Brush ErrorBrush = FreezeBrush(186, 26, 26);              // #BA1A1A
        public static readonly Brush BgSurfaceBrush = FreezeBrush(248, 249, 255);        // #F8F9FF
        public static readonly Brush SurfaceLowBrush = FreezeBrush(242, 243, 250);       // #F2F3FA
        public static readonly Brush SurfaceContainerBrush = FreezeBrush(236, 238, 245); // #ECEEF5
        public static readonly Brush SurfaceHighBrush = FreezeBrush(230, 232, 239);      // #E6E8EF
        public static readonly Brush OnSurfaceBrush = FreezeBrush(25, 28, 33);           // #191C21
        public static readonly Brush OnSurfaceVariantBrush = FreezeBrush(65, 71, 81);    // #414751
        public static readonly Brush OutlineBrush = FreezeBrush(113, 119, 130);          // #717782
        public static readonly Brush OutlineVariantBrush = FreezeBrush(193, 199, 211);   // #C1C7D3

        public static readonly FontFamily DisplayFont = new FontFamily("Red Hat Display, Segoe UI");
        public static readonly FontFamily BodyFont = new FontFamily("Radio Canada Big, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Source Code Pro, Consolas");

        public static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static Style CreateRoundedButtonStyle(
            Brush normalBg,
            Brush hoverBg,
            Brush fg,
            Brush? borderBrush,
            Thickness borderThickness,
            double cornerRadius = 6)
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.ForegroundProperty, fg));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, normalBg);
            bd.SetValue(Border.BorderBrushProperty, borderBrush ?? Brushes.Transparent);
            bd.SetValue(Border.BorderThicknessProperty, borderThickness);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(content);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = bd };

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            template.Triggers.Add(hoverTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "bd"));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateFileItemContainerStyle()
        {
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 6)));

            var cardBorder = new FrameworkElementFactory(typeof(Border), "cardBorder");
            cardBorder.SetValue(Border.BackgroundProperty, Brushes.White);
            cardBorder.SetValue(Border.BorderBrushProperty, OutlineVariantBrush);
            cardBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            cardBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            cardBorder.SetValue(Border.PaddingProperty, new Thickness(12, 8, 10, 8));
            cardBorder.SetValue(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand);

            cardBorder.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

            var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = cardBorder };

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceContainerBrush, "cardBorder"));
            template.Triggers.Add(hoverTrigger);

            var selectedTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selectedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceLowBrush, "cardBorder"));
            selectedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, PrimaryCobaltBrush, "cardBorder"));
            selectedTrigger.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1.5), "cardBorder"));
            template.Triggers.Add(selectedTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateRoundedComboBoxStyle()
        {
            var style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.ForegroundProperty, OnSurfaceBrush));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));
            itemStyle.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var itemBd = new FrameworkElementFactory(typeof(Border), "itemBd");
            itemBd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            itemBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            itemBd.SetValue(Border.PaddingProperty, new Thickness(8, 6, 8, 6));
            itemBd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

            var itemTemplate = new ControlTemplate(typeof(ComboBoxItem)) { VisualTree = itemBd };
            var itemHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            itemHover.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceContainerBrush, "itemBd"));
            itemTemplate.Triggers.Add(itemHover);

            var itemSelBd = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            itemSelBd.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceLowBrush, "itemBd"));
            itemTemplate.Triggers.Add(itemSelBd);
            itemStyle.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate));

            var itemSelFg = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            itemSelFg.Setters.Add(new Setter(Control.ForegroundProperty, PrimaryCobaltBrush));
            itemSelFg.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            itemStyle.Triggers.Add(itemSelFg);
            style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, itemStyle));

            var toggleBd = new FrameworkElementFactory(typeof(Border), "cboBd");
            toggleBd.SetValue(Border.BackgroundProperty, Brushes.White);
            toggleBd.SetValue(Border.BorderBrushProperty, OutlineVariantBrush);
            toggleBd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            toggleBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));

            var toggleGrid = new FrameworkElementFactory(typeof(Grid));
            var tCol0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            tCol0.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var tCol1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            tCol1.SetValue(ColumnDefinition.WidthProperty, new GridLength(28));
            toggleGrid.AppendChild(tCol0);
            toggleGrid.AppendChild(tCol1);

            var arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.SetValue(Grid.ColumnProperty, 1);
            arrow.SetValue(TextBlock.TextProperty, "▾");
            arrow.SetValue(TextBlock.FontSizeProperty, 11.0);
            arrow.SetValue(TextBlock.ForegroundProperty, OnSurfaceVariantBrush);
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            toggleGrid.AppendChild(arrow);
            toggleBd.AppendChild(toggleGrid);

            var toggleTemplate = new ControlTemplate(typeof(ToggleButton)) { VisualTree = toggleBd };
            var cboHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            cboHover.Setters.Add(new Setter(Border.BackgroundProperty, SurfaceLowBrush, "cboBd"));
            cboHover.Setters.Add(new Setter(Border.BorderBrushProperty, OutlineBrush, "cboBd"));
            toggleTemplate.Triggers.Add(cboHover);

            var cboOpen = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            cboOpen.Setters.Add(new Setter(Border.BorderBrushProperty, PrimaryCobaltBrush, "cboBd"));
            cboOpen.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1.5), "cboBd"));
            toggleTemplate.Triggers.Add(cboOpen);

            var rootGrid = new FrameworkElementFactory(typeof(Grid));
            rootGrid.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var toggleBtn = new FrameworkElementFactory(typeof(ToggleButton), "ToggleButton");
            toggleBtn.SetValue(Control.TemplateProperty, toggleTemplate);
            toggleBtn.SetValue(FrameworkElement.FocusableProperty, false);
            toggleBtn.SetValue(ButtonBase.ClickModeProperty, ClickMode.Press);
            toggleBtn.SetValue(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand);
            toggleBtn.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen")
            {
                Mode = BindingMode.TwoWay,
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            rootGrid.AppendChild(toggleBtn);

            var contentSite = new FrameworkElementFactory(typeof(ContentPresenter), "ContentSite");
            contentSite.SetValue(UIElement.IsHitTestVisibleProperty, false);
            contentSite.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 4, 28, 4));
            contentSite.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentSite.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            contentSite.SetBinding(ContentPresenter.ContentProperty, new Binding("SelectionBoxItem")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            contentSite.SetBinding(ContentPresenter.ContentTemplateProperty, new Binding("ItemTemplate")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            contentSite.SetBinding(ContentPresenter.ContentStringFormatProperty, new Binding("ItemStringFormat")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            rootGrid.AppendChild(contentSite);

            var popup = new FrameworkElementFactory(typeof(Popup), "PART_Popup");
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(FrameworkElement.FocusableProperty, false);
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.PopupAnimationProperty, PopupAnimation.Slide);
            popup.SetBinding(Popup.IsOpenProperty, new Binding("IsDropDownOpen")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            popup.SetBinding(FrameworkElement.MinWidthProperty, new Binding("ActualWidth")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            var dropBorder = new FrameworkElementFactory(typeof(Border));
            dropBorder.SetValue(Border.BackgroundProperty, Brushes.White);
            dropBorder.SetValue(Border.BorderBrushProperty, OutlineVariantBrush);
            dropBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            dropBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            dropBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 3, 0, 6));
            dropBorder.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            dropBorder.SetValue(UIElement.EffectProperty, new DropShadowEffect
            {
                BlurRadius = 10,
                ShadowDepth = 2,
                Opacity = 0.10,
                Color = Colors.Black
            });

            var sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.SetValue(FrameworkElement.MaxHeightProperty, 220.0);
            sv.SetValue(FrameworkElement.MarginProperty, new Thickness(3));
            sv.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            sv.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);

            sv.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            dropBorder.AppendChild(sv);
            popup.AppendChild(dropBorder);
            rootGrid.AppendChild(popup);

            var cboTemplate = new ControlTemplate(typeof(ComboBox)) { VisualTree = rootGrid };
            style.Setters.Add(new Setter(Control.TemplateProperty, cboTemplate));
            return style;
        }

        public static DataTemplate CreateDisplayTextTemplate(string propertyName)
        {
            var template = new DataTemplate();
            var tb = new FrameworkElementFactory(typeof(TextBlock));
            tb.SetBinding(TextBlock.TextProperty, new Binding(propertyName));
            tb.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            tb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            template.VisualTree = tb;
            return template;
        }

        public static Style CreateRoundedTextBoxStyle()
        {
            var style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.ForegroundProperty, OnSurfaceBrush));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, OutlineVariantBrush));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(FrameworkElement.FocusableProperty, false);
            host.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            bd.AppendChild(host);

            var template = new ControlTemplate(typeof(TextBox)) { VisualTree = bd };
            var focusTrigger = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, PrimaryCobaltBrush, "bd"));
            focusTrigger.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1.5), "bd"));
            template.Triggers.Add(focusTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static ComboBox BuildRoundedCombo(
            Style comboStyle,
            System.Collections.IEnumerable items,
            string valuePath,
            string displayProperty,
            object dataContextTarget,
            string boundProperty,
            double height = 32)
        {
            var cbo = new ComboBox
            {
                Height = height,
                FontSize = 12,
                Style = comboStyle,
                ItemsSource = items,
                SelectedValuePath = valuePath,
                ItemTemplate = CreateDisplayTextTemplate(displayProperty),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            cbo.SetBinding(Selector.SelectedValueProperty, new Binding(boundProperty)
            {
                Source = dataContextTarget,
                Mode = BindingMode.TwoWay
            });
            return cbo;
        }
    }
}
