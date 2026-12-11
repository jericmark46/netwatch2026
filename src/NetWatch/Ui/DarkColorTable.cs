namespace NetWatch;

internal sealed class DarkColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => UiTheme.Surface;
    public override Color ImageMarginGradientBegin => UiTheme.Surface;
    public override Color ImageMarginGradientMiddle => UiTheme.Surface;
    public override Color ImageMarginGradientEnd => UiTheme.Surface;
    public override Color MenuBorder => UiTheme.Border;
    public override Color MenuItemBorder => UiTheme.Border;
    public override Color MenuItemSelected => UiTheme.SurfaceAlt;
    public override Color MenuItemSelectedGradientBegin => UiTheme.SurfaceAlt;
    public override Color MenuItemSelectedGradientEnd => UiTheme.SurfaceAlt;
    public override Color SeparatorDark => UiTheme.Border;
    public override Color SeparatorLight => UiTheme.Bg;
    public override Color CheckBackground => UiTheme.SurfaceAlt;
    public override Color CheckSelectedBackground => UiTheme.SurfaceAlt;
    public override Color ButtonSelectedHighlight => UiTheme.SurfaceAlt;
    public override Color ButtonSelectedGradientBegin => UiTheme.SurfaceAlt;
    public override Color ButtonSelectedGradientEnd => UiTheme.SurfaceAlt;
    public override Color ButtonSelectedBorder => UiTheme.Border;
}
