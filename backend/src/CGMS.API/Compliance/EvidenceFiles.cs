using System.Text;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Compliance;

internal sealed record EvidenceInfo(Guid Id, string FileName, string? Note, DateTimeOffset SubmittedAt);

internal static class EvidenceFiles
{
    public const int MaximumSize = 5 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    public static string GetFileName(IFormFile file)
    {
        var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Where(character => !char.IsControl(character) && !invalid.Contains(character)).ToArray()).Trim();
    }

    public static bool IsSupported(string fileName, byte[] contents) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => contents.AsSpan().StartsWith("%PDF-"u8),
        ".png" => contents.AsSpan().StartsWith(PngSignature),
        ".jpg" or ".jpeg" => contents.AsSpan().StartsWith(JpegSignature),
        ".txt" => IsPlainText(contents),
        _ => false
    };

    private static bool IsPlainText(byte[] contents)
    {
        try
        {
            return StrictUtf8.GetString(contents).All(character =>
                !char.IsControl(character) || character is '\r' or '\n' or '\t');
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    public static async Task<IActionResult> DownloadAsync(IQueryable<ComplianceEvidence> query, HttpContext context,
        CancellationToken cancellationToken)
    {
        var file = await query.Select(evidence => new { evidence.FileName, evidence.Content })
            .SingleOrDefaultAsync(cancellationToken);
        if (file is null)
        {
            return new NotFoundResult();
        }

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return new FileContentResult(file.Content, "application/octet-stream") { FileDownloadName = file.FileName };
    }
}
