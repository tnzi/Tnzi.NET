namespace Tnzi.Imaging.Tests;

/// <summary>font-reference.json 的结构：fontTools 读出的一个字面。</summary>
internal sealed record FontReference(
    string File,
    string Sha256,
    int FaceIndex,
    string Family,
    bool Bold,
    int UnitsPerEm,
    int Ascender,
    int Descender,
    FontReferenceSample[] Samples);
