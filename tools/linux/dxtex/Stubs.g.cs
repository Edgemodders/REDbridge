// Generated from DirectXTexNet.dll: every abstract member the spike does not implement refuses.
namespace DirectXTexNet;

public sealed partial class TexHelperImpl
{
    public override global::System.Boolean IsBGR(global::DirectXTexNet.DXGI_FORMAT fmt) => throw NS("IsBGR");
    public override global::System.Int32 BytesPerBlock(global::DirectXTexNet.DXGI_FORMAT fmt) => throw NS("BytesPerBlock");
    public override global::System.Int64 ComputeScanlines(global::DirectXTexNet.DXGI_FORMAT fmt, global::System.Int32 height) => throw NS("ComputeScanlines");
    public override global::System.Int32 ComputeImageIndex(global::DirectXTexNet.TexMetadata metadata, global::System.Int32 mip, global::System.Int32 item, global::System.Int32 slice) => throw NS("ComputeImageIndex");
    public override global::DirectXTexNet.DXGI_FORMAT MakeTypelessUNORM(global::DirectXTexNet.DXGI_FORMAT fmt) => throw NS("MakeTypelessUNORM");
    public override global::DirectXTexNet.DXGI_FORMAT MakeTypelessFLOAT(global::DirectXTexNet.DXGI_FORMAT fmt) => throw NS("MakeTypelessFLOAT");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromDDSMemory(global::System.IntPtr pSource, global::System.Int64 size, global::DirectXTexNet.DDS_FLAGS flags) => throw NS("GetMetadataFromDDSMemory");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromDDSFile(global::System.String szFile, global::DirectXTexNet.DDS_FLAGS flags) => throw NS("GetMetadataFromDDSFile");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromHDRMemory(global::System.IntPtr pSource, global::System.Int64 size) => throw NS("GetMetadataFromHDRMemory");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromHDRFile(global::System.String szFile) => throw NS("GetMetadataFromHDRFile");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromTGAMemory(global::System.IntPtr pSource, global::System.Int64 size) => throw NS("GetMetadataFromTGAMemory");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromTGAFile(global::System.String szFile) => throw NS("GetMetadataFromTGAFile");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromWICMemory(global::System.IntPtr pSource, global::System.Int64 size, global::DirectXTexNet.WIC_FLAGS flags) => throw NS("GetMetadataFromWICMemory");
    public override global::DirectXTexNet.TexMetadata GetMetadataFromWICFile(global::System.String szFile, global::DirectXTexNet.WIC_FLAGS flags) => throw NS("GetMetadataFromWICFile");
    public override global::DirectXTexNet.ScratchImage Initialize(global::DirectXTexNet.TexMetadata mdata, global::DirectXTexNet.CP_FLAGS flags) => throw NS("Initialize");
    public override global::DirectXTexNet.ScratchImage Initialize1D(global::DirectXTexNet.DXGI_FORMAT fmt, global::System.Int32 length, global::System.Int32 arraySize, global::System.Int32 mipLevels, global::DirectXTexNet.CP_FLAGS flags) => throw NS("Initialize1D");
    public override global::DirectXTexNet.ScratchImage Initialize3D(global::DirectXTexNet.DXGI_FORMAT fmt, global::System.Int32 width, global::System.Int32 height, global::System.Int32 depth, global::System.Int32 mipLevels, global::DirectXTexNet.CP_FLAGS flags) => throw NS("Initialize3D");
    public override global::DirectXTexNet.ScratchImage InitializeCube(global::DirectXTexNet.DXGI_FORMAT fmt, global::System.Int32 width, global::System.Int32 height, global::System.Int32 nCubes, global::System.Int32 mipLevels, global::DirectXTexNet.CP_FLAGS flags) => throw NS("InitializeCube");
    public override global::DirectXTexNet.ScratchImage InitializeTemporary(global::DirectXTexNet.Image[] images, global::DirectXTexNet.TexMetadata metadata, global::System.IDisposable[] takeOwnershipOf) => throw NS("InitializeTemporary");
    public override global::DirectXTexNet.ScratchImage LoadFromHDRMemory(global::System.IntPtr pSource, global::System.Int64 size) => throw NS("LoadFromHDRMemory");
    public override global::DirectXTexNet.ScratchImage LoadFromHDRFile(global::System.String szFile) => throw NS("LoadFromHDRFile");
    public override global::DirectXTexNet.ScratchImage LoadFromWICMemory(global::System.IntPtr pSource, global::System.Int64 size, global::DirectXTexNet.WIC_FLAGS flags) => throw NS("LoadFromWICMemory");
    public override global::DirectXTexNet.ScratchImage LoadFromWICFile(global::System.String szFile, global::DirectXTexNet.WIC_FLAGS flags) => throw NS("LoadFromWICFile");
    public override void ComputeMSE(global::DirectXTexNet.Image image1, global::DirectXTexNet.Image image2, out global::System.Single mse, out global::DirectXTexNet.MseV mseV, global::DirectXTexNet.CMSE_FLAGS flags) => throw NS("ComputeMSE");
    public override global::System.IntPtr GetWICFactory(global::System.Boolean iswic2) => throw NS("GetWICFactory");
    public override void SetWICFactory(global::System.IntPtr pWIC) => throw NS("SetWICFactory");
    public override global::System.Boolean IsSupportedTexture(global::System.IntPtr pDevice, global::DirectXTexNet.TexMetadata metadata) => throw NS("IsSupportedTexture");
    public override global::DirectXTexNet.ScratchImage CaptureTexture(global::System.IntPtr pDevice, global::System.IntPtr pContext, global::System.IntPtr pSource) => throw NS("CaptureTexture");
}

public sealed partial class ScratchImageImpl
{
    public override global::System.Boolean OverrideFormat(global::DirectXTexNet.DXGI_FORMAT f) => throw NS("OverrideFormat");
    public override global::System.Boolean IsAlphaAllOpaque() => throw NS("IsAlphaAllOpaque");
    public override global::DirectXTexNet.ScratchImage CreateImageCopy(global::System.Int32 imageIndex, global::System.Boolean allow1D, global::DirectXTexNet.CP_FLAGS flags) => throw NS("CreateImageCopy");
    public override global::DirectXTexNet.ScratchImage CreateArrayCopy(global::System.Int32 startIndex, global::System.Int32 nImages, global::System.Boolean allow1D, global::DirectXTexNet.CP_FLAGS flags) => throw NS("CreateArrayCopy");
    public override global::DirectXTexNet.ScratchImage CreateCubeCopy(global::System.Int32 startIndex, global::System.Int32 nImages, global::DirectXTexNet.CP_FLAGS flags) => throw NS("CreateCubeCopy");
    public override global::DirectXTexNet.ScratchImage CreateVolumeCopy(global::System.Int32 startIndex, global::System.Int32 depth, global::DirectXTexNet.CP_FLAGS flags) => throw NS("CreateVolumeCopy");
    public override global::System.IO.UnmanagedMemoryStream SaveToHDRMemory(global::System.Int32 imageIndex) => throw NS("SaveToHDRMemory");
    public override void SaveToHDRFile(global::System.Int32 imageIndex, global::System.String szFile) => throw NS("SaveToHDRFile");
    public override void SaveToDDSFile(global::System.Int32 imageIndex, global::DirectXTexNet.DDS_FLAGS flags, global::System.String szFile) => throw NS("SaveToDDSFile");
    public override global::System.IO.UnmanagedMemoryStream SaveToWICMemory(global::System.Int32 startIndex, global::System.Int32 nImages, global::DirectXTexNet.WIC_FLAGS flags, global::System.Guid guidContainerFormat) => throw NS("SaveToWICMemory");
    public override void SaveToWICFile(global::System.Int32 startIndex, global::System.Int32 nImages, global::DirectXTexNet.WIC_FLAGS flags, global::System.Guid guidContainerFormat, global::System.String szFile) => throw NS("SaveToWICFile");
    public override global::System.IO.UnmanagedMemoryStream SaveToJPGMemory(global::System.Int32 imageIndex, global::System.Single quality) => throw NS("SaveToJPGMemory");
    public override void SaveToJPGFile(global::System.Int32 imageIndex, global::System.Single quality, global::System.String szFile) => throw NS("SaveToJPGFile");
    public override global::DirectXTexNet.ScratchImage Resize(global::System.Int32 imageIndex, global::System.Int32 width, global::System.Int32 height, global::DirectXTexNet.TEX_FILTER_FLAGS filter) => throw NS("Resize");
    public override global::DirectXTexNet.ScratchImage Resize(global::System.Int32 width, global::System.Int32 height, global::DirectXTexNet.TEX_FILTER_FLAGS filter) => throw NS("Resize");
    public override global::DirectXTexNet.ScratchImage ConvertToSinglePlane(global::System.Int32 imageIndex) => throw NS("ConvertToSinglePlane");
    public override global::DirectXTexNet.ScratchImage ConvertToSinglePlane() => throw NS("ConvertToSinglePlane");
    public override global::DirectXTexNet.ScratchImage GenerateMipMaps(global::System.Int32 imageIndex, global::DirectXTexNet.TEX_FILTER_FLAGS filter, global::System.Int32 levels, global::System.Boolean allow1D) => throw NS("GenerateMipMaps");
    public override global::DirectXTexNet.ScratchImage GenerateMipMaps3D(global::System.Int32 startIndex, global::System.Int32 depth, global::DirectXTexNet.TEX_FILTER_FLAGS filter, global::System.Int32 levels) => throw NS("GenerateMipMaps3D");
    public override global::DirectXTexNet.ScratchImage GenerateMipMaps3D(global::DirectXTexNet.TEX_FILTER_FLAGS filter, global::System.Int32 levels) => throw NS("GenerateMipMaps3D");
    public override global::DirectXTexNet.ScratchImage PremultiplyAlpha(global::System.Int32 imageIndex, global::DirectXTexNet.TEX_PMALPHA_FLAGS flags) => throw NS("PremultiplyAlpha");
    public override global::DirectXTexNet.ScratchImage PremultiplyAlpha(global::DirectXTexNet.TEX_PMALPHA_FLAGS flags) => throw NS("PremultiplyAlpha");
    public override global::DirectXTexNet.ScratchImage Compress(global::System.Int32 imageIndex, global::DirectXTexNet.DXGI_FORMAT format, global::DirectXTexNet.TEX_COMPRESS_FLAGS compress, global::System.Single threshold) => throw NS("Compress");
    public override global::DirectXTexNet.ScratchImage Compress(global::System.Int32 imageIndex, global::System.IntPtr pDevice, global::DirectXTexNet.DXGI_FORMAT format, global::DirectXTexNet.TEX_COMPRESS_FLAGS compress, global::System.Single alphaWeight) => throw NS("Compress");
    public override global::DirectXTexNet.ScratchImage Compress(global::System.IntPtr pDevice, global::DirectXTexNet.DXGI_FORMAT format, global::DirectXTexNet.TEX_COMPRESS_FLAGS compress, global::System.Single alphaWeight) => throw NS("Compress");
    public override global::DirectXTexNet.ScratchImage ComputeNormalMap(global::System.Int32 imageIndex, global::DirectXTexNet.CNMAP_FLAGS flags, global::System.Single amplitude, global::DirectXTexNet.DXGI_FORMAT format) => throw NS("ComputeNormalMap");
    public override global::DirectXTexNet.ScratchImage ComputeNormalMap(global::DirectXTexNet.CNMAP_FLAGS flags, global::System.Single amplitude, global::DirectXTexNet.DXGI_FORMAT format) => throw NS("ComputeNormalMap");
    public override void EvaluateImage(global::System.Int32 imageIndex, global::DirectXTexNet.EvaluatePixelsDelegate pixelFunc) => throw NS("EvaluateImage");
    public override void EvaluateImage(global::DirectXTexNet.EvaluatePixelsDelegate pixelFunc) => throw NS("EvaluateImage");
    public override global::DirectXTexNet.ScratchImage TransformImage(global::System.Int32 imageIndex, global::DirectXTexNet.TransformPixelsDelegate pixelFunc) => throw NS("TransformImage");
    public override global::DirectXTexNet.ScratchImage TransformImage(global::DirectXTexNet.TransformPixelsDelegate pixelFunc) => throw NS("TransformImage");
    public override global::System.IntPtr CreateTexture(global::System.IntPtr pDevice) => throw NS("CreateTexture");
    public override global::System.IntPtr CreateShaderResourceView(global::System.IntPtr pDevice) => throw NS("CreateShaderResourceView");
    public override global::System.IntPtr CreateTextureEx(global::System.IntPtr pDevice, global::DirectXTexNet.D3D11_USAGE usage, global::DirectXTexNet.D3D11_BIND_FLAG bindFlags, global::DirectXTexNet.D3D11_CPU_ACCESS_FLAG cpuAccessFlags, global::DirectXTexNet.D3D11_RESOURCE_MISC_FLAG miscFlags, global::DirectXTexNet.CREATETEX_FLAGS flags) => throw NS("CreateTextureEx");
    public override global::System.IntPtr CreateShaderResourceViewEx(global::System.IntPtr pDevice, global::DirectXTexNet.D3D11_USAGE usage, global::DirectXTexNet.D3D11_BIND_FLAG bindFlags, global::DirectXTexNet.D3D11_CPU_ACCESS_FLAG cpuAccessFlags, global::DirectXTexNet.D3D11_RESOURCE_MISC_FLAG miscFlags, global::DirectXTexNet.CREATETEX_FLAGS flags) => throw NS("CreateShaderResourceViewEx");
}
