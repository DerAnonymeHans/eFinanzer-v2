using System.Net.Http.Json;

namespace eFinanzer.Tests.Infrastructure;

public static class JsonFormContent
{
    public static MultipartFormDataContent Create(object data, params (string Name, string FileName, byte[] Content)[] files)
    {
        var form = new MultipartFormDataContent { { JsonContent.Create(data), "data" } };
        foreach (var (name, fileName, content) in files)
            form.Add(new ByteArrayContent(content), name, fileName);
        return form;
    }
}
