using AnewHr.Application.Common.Security;
using QRCoder;

namespace AnewHr.Infrastructure.Security;

/// <summary>The enrolment link as an SVG QR code, drawn on the server (QRCoder, MIT; plan 0004).</summary>
public sealed class QrCodeSvg : IQrCodeRenderer
{
    public string Svg(string text)
    {
        using var generator = new QRCodeGenerator();
        using QRCodeData data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(4);
    }
}
