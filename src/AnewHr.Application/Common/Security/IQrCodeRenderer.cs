namespace AnewHr.Application.Common.Security;

/// <summary>Draws text as a scannable QR code (spec 0004, Requirement 3).</summary>
public interface IQrCodeRenderer
{
    /// <summary>An SVG document; it holds no script.</summary>
    string Svg(string text);
}
