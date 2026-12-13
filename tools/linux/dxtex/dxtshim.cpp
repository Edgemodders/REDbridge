// Spike: a C surface over DirectXTex for a managed DirectXTexNetImpl on Linux.
// Every function that makes an image returns a new ScratchImage* (or null, with *hr set).
#include <cstdint>
#include <cstring>
#include <memory>
#include <vector>
#include <algorithm>
#include <DirectXTex.h>

using namespace DirectX;

extern "C" {

struct DxtMeta { int64_t width, height, depth, arraySize, mipLevels; uint32_t miscFlags, miscFlags2, format, dimension; };
struct DxtImage { int64_t width, height; uint32_t format; int64_t rowPitch, slicePitch; uint8_t* pixels; };

static void toMeta(const TexMetadata& m, DxtMeta* out) {
    out->width = m.width; out->height = m.height; out->depth = m.depth; out->arraySize = m.arraySize; out->mipLevels = m.mipLevels;
    out->miscFlags = m.miscFlags; out->miscFlags2 = m.miscFlags2; out->format = m.format; out->dimension = m.dimension;
}

void dxt_free(ScratchImage* s) { delete s; }

void dxt_meta(ScratchImage* s, DxtMeta* out) { toMeta(s->GetMetadata(), out); }

int64_t dxt_image_count(ScratchImage* s) { return (int64_t)s->GetImageCount(); }

int dxt_image(ScratchImage* s, int64_t idx, DxtImage* out) {
    if (idx < 0 || (size_t)idx >= s->GetImageCount()) return 0;
    const Image& i = s->GetImages()[idx];
    out->width = i.width; out->height = i.height; out->format = i.format; out->rowPitch = i.rowPitch; out->slicePitch = i.slicePitch; out->pixels = i.pixels;
    return 1;
}

uint8_t* dxt_pixels(ScratchImage* s) { return s->GetPixels(); }
int64_t dxt_pixels_size(ScratchImage* s) { return (int64_t)s->GetPixelsSize(); }

int64_t dxt_compute_index(ScratchImage* s, int64_t mip, int64_t item, int64_t slice) {
    size_t i = s->GetMetadata().ComputeIndex(mip, item, slice);
    return i == size_t(-1) ? -1 : (int64_t)i;
}

ScratchImage* dxt_load_dds(const void* data, int64_t size, uint32_t flags, DxtMeta* meta, int32_t* hr) {
    auto s = std::make_unique<ScratchImage>();
    TexMetadata m;
    *hr = LoadFromDDSMemory(static_cast<const uint8_t*>(data), (size_t)size, (DDS_FLAGS)flags, &m, *s);
    if (FAILED(*hr)) return nullptr;
    if (meta) toMeta(m, meta);
    return s.release();
}

ScratchImage* dxt_load_tga(const void* data, int64_t size, DxtMeta* meta, int32_t* hr) {
    auto s = std::make_unique<ScratchImage>();
    TexMetadata m;
    *hr = LoadFromTGAMemory(static_cast<const uint8_t*>(data), (size_t)size, TGA_FLAGS_NONE, &m, *s);
    if (FAILED(*hr)) return nullptr;
    if (meta) toMeta(m, meta);
    return s.release();
}

ScratchImage* dxt_init2d(uint32_t fmt, int64_t w, int64_t h, int64_t arraySize, int64_t mips, uint32_t cpFlags, int32_t* hr) {
    auto s = std::make_unique<ScratchImage>();
    *hr = s->Initialize2D((DXGI_FORMAT)fmt, w, h, arraySize, mips, (CP_FLAGS)cpFlags);
    return FAILED(*hr) ? nullptr : s.release();
}

ScratchImage* dxt_init3d(uint32_t fmt, int64_t w, int64_t h, int64_t depth, int64_t mips, uint32_t cpFlags, int32_t* hr) {
    auto s = std::make_unique<ScratchImage>();
    *hr = s->Initialize3D((DXGI_FORMAT)fmt, w, h, depth, mips, (CP_FLAGS)cpFlags);
    return FAILED(*hr) ? nullptr : s.release();
}

// idx < 0: every image of s; otherwise the one image.
#define IMAGES(s, idx) ((idx) < 0 ? (s)->GetImages() : (s)->GetImages() + (idx)), ((idx) < 0 ? (s)->GetImageCount() : 1)
static TexMetadata metaFor(ScratchImage* s, int64_t idx) {
    TexMetadata m = s->GetMetadata();
    if (idx >= 0) {
        const Image& i = s->GetImages()[idx];
        m.width = i.width; m.height = i.height; m.depth = 1; m.arraySize = 1; m.mipLevels = 1; m.miscFlags &= ~TEX_MISC_TEXTURECUBE;
        if (m.dimension == TEX_DIMENSION_TEXTURE3D) m.dimension = TEX_DIMENSION_TEXTURE2D;
    }
    return m;
}

ScratchImage* dxt_decompress(ScratchImage* s, int64_t idx, uint32_t fmt, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    if (idx < 0) *hr = Decompress(s->GetImages(), s->GetImageCount(), s->GetMetadata(), (DXGI_FORMAT)fmt, *r);
    else *hr = Decompress(s->GetImages()[idx], (DXGI_FORMAT)fmt, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

ScratchImage* dxt_convert(ScratchImage* s, int64_t idx, uint32_t fmt, uint32_t filter, float threshold, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    TexMetadata m = metaFor(s, idx);
    *hr = Convert(IMAGES(s, idx), m, (DXGI_FORMAT)fmt, (TEX_FILTER_FLAGS)filter, threshold, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

// As a conversion through WIC (TEX_FILTER_FORCE_WIC) on Windows: WIC has no sRGB, so the pixels are
// converted as if both formats were linear and the result is labelled with the format asked for.
ScratchImage* dxt_convert_wic(ScratchImage* s, int64_t idx, uint32_t fmt, uint32_t filter, float threshold, int32_t* hr) {
    TexMetadata m = metaFor(s, idx);
    const Image* src = idx < 0 ? s->GetImages() : s->GetImages() + idx;
    size_t n = idx < 0 ? s->GetImageCount() : 1;
    std::vector<Image> linear(src, src + n);
    for (auto& i : linear) i.format = MakeLinear(i.format);
    m.format = MakeLinear(m.format);
    auto r = std::make_unique<ScratchImage>();
    if (m.format == MakeLinear((DXGI_FORMAT)fmt)) {
        // Only the sRGB label differs: the same pixels, relabelled.
        *hr = r->Initialize(m);
        if (FAILED(*hr)) return nullptr;
        if (r->GetImageCount() != n) { *hr = E_FAIL; return nullptr; }
        for (size_t i = 0; i < n; i++) {
            const Image& d = r->GetImages()[i];
            for (size_t y = 0; y < ComputeScanlines(d.format, d.height); y++)
                std::memcpy(d.pixels + y * d.rowPitch, linear[i].pixels + y * linear[i].rowPitch, std::min(d.rowPitch, linear[i].rowPitch));
        }
    } else {
        *hr = Convert(linear.data(), n, m, MakeLinear((DXGI_FORMAT)fmt), (TEX_FILTER_FLAGS)(filter & ~TEX_FILTER_FORCE_WIC), threshold, *r);
        if (FAILED(*hr)) return nullptr;
    }
    if (!r->OverrideFormat((DXGI_FORMAT)fmt)) { *hr = E_FAIL; return nullptr; }
    return r.release();
}

int dxt_override_format(ScratchImage* s, uint32_t fmt) { return s->OverrideFormat((DXGI_FORMAT)fmt) ? 1 : 0; }

ScratchImage* dxt_flip(ScratchImage* s, int64_t idx, uint32_t flags, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    TexMetadata m = metaFor(s, idx);
    *hr = FlipRotate(IMAGES(s, idx), m, (TEX_FR_FLAGS)flags, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

ScratchImage* dxt_compress(ScratchImage* s, int64_t idx, uint32_t fmt, uint32_t flags, float threshold, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    TexMetadata m = metaFor(s, idx);
    *hr = Compress(IMAGES(s, idx), m, (DXGI_FORMAT)fmt, (TEX_COMPRESS_FLAGS)flags, threshold, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

ScratchImage* dxt_mipmaps(ScratchImage* s, int64_t idx, uint32_t filter, int64_t levels, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    TexMetadata m = metaFor(s, idx);
    *hr = GenerateMipMaps(IMAGES(s, idx), m, (TEX_FILTER_FLAGS)filter, (size_t)levels, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

// A volume texture's mips: every depth slice of the top level, as DirectXTexNet's GenerateMipMaps3D(filter, levels).
ScratchImage* dxt_mipmaps3d(ScratchImage* s, uint32_t filter, int64_t levels, int32_t* hr) {
    const TexMetadata& m = s->GetMetadata();
    auto r = std::make_unique<ScratchImage>();
    *hr = GenerateMipMaps3D(s->GetImages(), m.depth, (TEX_FILTER_FLAGS)filter, (size_t)levels, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

ScratchImage* dxt_premultiply(ScratchImage* s, int64_t idx, uint32_t flags, int32_t* hr) {
    auto r = std::make_unique<ScratchImage>();
    TexMetadata m = metaFor(s, idx);
    *hr = PremultiplyAlpha(IMAGES(s, idx), m, (TEX_PMALPHA_FLAGS)flags, *r);
    return FAILED(*hr) ? nullptr : r.release();
}

// As DirectXTexNet's CreateCopyWithEmptyMipMaps: the top level of every item kept, `levels` mips made room for.
ScratchImage* dxt_copy_empty_mips(ScratchImage* s, int64_t levels, uint32_t fmt, uint32_t cpFlags, int zero, int32_t* hr) {
    const TexMetadata& m = s->GetMetadata();
    TexMetadata n = m;
    n.mipLevels = (size_t)levels;
    n.format = (DXGI_FORMAT)fmt;
    auto r = std::make_unique<ScratchImage>();
    *hr = r->Initialize(n, (CP_FLAGS)cpFlags);
    if (FAILED(*hr)) return nullptr;
    if (zero) std::memset(r->GetPixels(), 0, r->GetPixelsSize());
    for (size_t item = 0; item < m.arraySize; item++) {
        const Image* src = s->GetImage(0, item, 0);
        const Image* dst = r->GetImage(0, item, 0);
        if (!src || !dst) { *hr = E_FAIL; return nullptr; }
        *hr = CopyRectangle(*src, Rect(0, 0, src->width, src->height), *dst, TEX_FILTER_DEFAULT, 0, 0);
        if (FAILED(*hr)) return nullptr;
    }
    return r.release();
}

int dxt_save_dds(ScratchImage* s, int64_t idx, uint32_t flags, uint8_t** data, int64_t* size, int32_t* hr) {
    Blob b;
    TexMetadata m = metaFor(s, idx);
    *hr = SaveToDDSMemory(IMAGES(s, idx), m, (DDS_FLAGS)flags, b);
    if (FAILED(*hr)) return 0;
    *size = (int64_t)b.GetBufferSize();
    *data = new uint8_t[*size];
    std::memcpy(*data, b.GetBufferPointer(), *size);
    return 1;
}

int dxt_save_tga(ScratchImage* s, int64_t idx, uint8_t** data, int64_t* size, int32_t* hr) {
    Blob b;
    *hr = SaveToTGAMemory(s->GetImages()[idx < 0 ? 0 : idx], TGA_FLAGS_NONE, b);
    if (FAILED(*hr)) return 0;
    *size = (int64_t)b.GetBufferSize();
    *data = new uint8_t[*size];
    std::memcpy(*data, b.GetBufferPointer(), *size);
    return 1;
}

void dxt_free_bytes(uint8_t* data) { delete[] data; }

int dxt_is_valid(uint32_t f) { return IsValid((DXGI_FORMAT)f); }
int dxt_is_compressed(uint32_t f) { return IsCompressed((DXGI_FORMAT)f); }
int dxt_is_packed(uint32_t f) { return IsPacked((DXGI_FORMAT)f); }
int dxt_is_video(uint32_t f) { return IsVideo((DXGI_FORMAT)f); }
int dxt_is_planar(uint32_t f) { return IsPlanar((DXGI_FORMAT)f); }
int dxt_is_palettized(uint32_t f) { return IsPalettized((DXGI_FORMAT)f); }
int dxt_is_depth_stencil(uint32_t f) { return IsDepthStencil((DXGI_FORMAT)f); }
int dxt_is_srgb(uint32_t f) { return IsSRGB((DXGI_FORMAT)f); }
int dxt_is_typeless(uint32_t f, int partial) { return IsTypeless((DXGI_FORMAT)f, partial != 0); }
int dxt_has_alpha(uint32_t f) { return HasAlpha((DXGI_FORMAT)f); }
int64_t dxt_bits_per_pixel(uint32_t f) { return (int64_t)BitsPerPixel((DXGI_FORMAT)f); }
int64_t dxt_bits_per_color(uint32_t f) { return (int64_t)BitsPerColor((DXGI_FORMAT)f); }
uint32_t dxt_make_srgb(uint32_t f) { return MakeSRGB((DXGI_FORMAT)f); }
uint32_t dxt_make_linear(uint32_t f) { return MakeLinear((DXGI_FORMAT)f); }
uint32_t dxt_make_typeless(uint32_t f) { return MakeTypeless((DXGI_FORMAT)f); }
int32_t dxt_compute_pitch(uint32_t f, int64_t w, int64_t h, int64_t* row, int64_t* slice, uint32_t flags) {
    size_t r = 0, s = 0;
    HRESULT hr = ComputePitch((DXGI_FORMAT)f, (size_t)w, (size_t)h, r, s, (CP_FLAGS)flags);
    *row = (int64_t)r; *slice = (int64_t)s;
    return hr;
}
int32_t dxt_copy_rectangle(const DxtImage* src, int64_t x, int64_t y, int64_t w, int64_t h, const DxtImage* dst, uint32_t filter, int64_t xOff, int64_t yOff) {
    Image s{ (size_t)src->width, (size_t)src->height, (DXGI_FORMAT)src->format, (size_t)src->rowPitch, (size_t)src->slicePitch, src->pixels };
    Image d{ (size_t)dst->width, (size_t)dst->height, (DXGI_FORMAT)dst->format, (size_t)dst->rowPitch, (size_t)dst->slicePitch, dst->pixels };
    return CopyRectangle(s, Rect((size_t)x, (size_t)y, (size_t)w, (size_t)h), d, (TEX_FILTER_FLAGS)filter, (size_t)xOff, (size_t)yOff);
}

}
