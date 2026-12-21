namespace Siesvy.Documents;

internal sealed record LoadedDocument(string Path, string Name, string Csv, DocumentSidecar Settings);
