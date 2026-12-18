/* heif.exe IN OUTPREFIX – writes every picture in an Apple .heic as OUTPREFIX0.bmp, OUTPREFIX1.bmp …
   Prints one line per finished picture ("1/8"). Uses libheif and libde265 (LGPL-3.0). */
#include <libheif/heif.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

static int fail(const char *what, struct heif_error e) { fprintf(stderr, "%s: %s\n", what, e.message ? e.message : "?"); return 1; }
static void p32(uint8_t *b, uint32_t v) { b[0] = v; b[1] = v >> 8; b[2] = v >> 16; b[3] = v >> 24; }

int wmain(int argc, wchar_t **argv)
{
    if (argc < 3) return 2;
    FILE *f = _wfopen(argv[1], L"rb");
    if (!f) { fprintf(stderr, "cannot open the file\n"); return 1; }
    _fseeki64(f, 0, SEEK_END); long long n = _ftelli64(f); _fseeki64(f, 0, SEEK_SET);
    if (n <= 0 || n > 1LL << 30) return 1;
    uint8_t *mem = malloc((size_t)n);
    if (!mem || fread(mem, 1, (size_t)n, f) != (size_t)n) return 1;
    fclose(f);
    struct heif_context *ctx = heif_context_alloc();
    struct heif_error e = heif_context_read_from_memory_without_copy(ctx, mem, (size_t)n, NULL);
    if (e.code) return fail("read", e);
    int count = heif_context_get_number_of_top_level_images(ctx);
    if (count < 1 || count > 64) return 1;
    heif_item_id ids[64];
    count = heif_context_get_list_of_top_level_image_IDs(ctx, ids, count);
    for (int i = 0; i < count; i++) {
        struct heif_image_handle *h; struct heif_image *im; int stride;
        if ((e = heif_context_get_image_handle(ctx, ids[i], &h)).code) return fail("picture", e);
        if ((e = heif_decode_image(h, &im, heif_colorspace_RGB, heif_chroma_interleaved_RGB, NULL)).code) return fail("decode", e);
        const uint8_t *px = heif_image_get_plane_readonly(im, heif_channel_interleaved, &stride);
        int w = heif_image_get_width(im, heif_channel_interleaved), ht = heif_image_get_height(im, heif_channel_interleaved);
        int row = (w * 3 + 3) & ~3;
        wchar_t name[2048];
        if (!px || swprintf(name, 2048, L"%ls%d.bmp", argv[2], i) < 0 || !(f = _wfopen(name, L"wb"))) return 1;
        uint8_t hd[54] = {'B', 'M'}, *line = calloc(1, row);
        p32(hd + 2, 54 + (uint32_t)row * ht); p32(hd + 10, 54); p32(hd + 14, 40); p32(hd + 18, w); p32(hd + 22, ht);
        hd[26] = 1; hd[28] = 24; p32(hd + 34, (uint32_t)row * ht);
        size_t ok = fwrite(hd, 54, 1, f);
        for (int y = ht - 1; y >= 0 && ok; y--) {
            const uint8_t *s = px + (size_t)y * stride;
            for (int x = 0; x < w; x++) { line[x * 3] = s[x * 3 + 2]; line[x * 3 + 1] = s[x * 3 + 1]; line[x * 3 + 2] = s[x * 3]; }
            ok = fwrite(line, row, 1, f);
        }
        free(line);
        if (fclose(f) || !ok) { fprintf(stderr, "disk full?\n"); return 1; }
        heif_image_release(im); heif_image_handle_release(h);
        printf("%d/%d\n", i + 1, count); fflush(stdout);
    }
    return 0;
}
