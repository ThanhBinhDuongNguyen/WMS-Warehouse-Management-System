using System.Security.Cryptography;
namespace NexusOms.WmsRma.Api.Services;
public static class EvidenceFiles
{
    public static (string Name,string Type,byte[] Content,string Hash) Decode(string? fileName,string? base64)
    {
        const int max=5*1024*1024;
        if(string.IsNullOrWhiteSpace(fileName)||string.IsNullOrWhiteSpace(base64)||base64.Length>(max+2)/3*4)throw new InvalidOperationException("Cần tệp chứng từ không rỗng, tối đa 5 MB.");
        var name=Path.GetFileName(fileName).Replace("\r","").Replace("\n","").Trim();
        if(name.Length is <1 or >200)throw new InvalidOperationException("Tên chứng từ không hợp lệ.");
        byte[] content;try{content=Convert.FromBase64String(base64);}catch(FormatException){throw new InvalidOperationException("Nội dung chứng từ không hợp lệ.");}
        var type=DetectType(content,Path.GetExtension(name).ToLowerInvariant());
        if(content.Length is 0 or >max||type is null)throw new InvalidOperationException("Chỉ nhận PDF, PNG, JPEG hoặc WebP đúng định dạng, tối đa 5 MB.");
        return(name,type,content,Convert.ToHexString(SHA256.HashData(content)));
    }
    public static string? DetectType(byte[] data, string extension)
    {
        var bytes = data.AsSpan();
        if (extension == ".png" && bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (extension is ".jpg" or ".jpeg" && bytes.StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        if (extension == ".webp" && bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        if (extension == ".pdf" && bytes.StartsWith("%PDF-"u8)) return "application/pdf";
        return null;
    }
}
