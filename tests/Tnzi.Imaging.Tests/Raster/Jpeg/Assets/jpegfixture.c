/*
 * Fixture helper for generate.py: does through the libjpeg API what the cjpeg / djpeg tools cannot.
 *
 *   jpegfixture cmyk <w> <h> <quality> <in.cmyk> <out.jpg>   4-component CMYK, Adobe transform 0
 *   jpegfixture ycck <w> <h> <quality> <in.cmyk> <out.jpg>   4-component YCCK, Adobe transform 2
 *   jpegfixture raw  <w> <h> <quality> <in.rgb>  <out.jpg> <h0>x<v0>,<h1>x<v1>,<h2>x<v2>
 *       YCbCr with arbitrary sampling factors (including non-integral ratios such as 3x2,2x1,1x2),
 *       written through raw_data_in so the library does not downsample; each component sample is
 *       the source pixel nearest to the sample's centre.
 *   jpegfixture decode <in.jpg> <out.rgba>
 *       Decodes to RGBA with interblock smoothing turned off, so that coefficients missing from a
 *       truncated progressive file stay zero instead of being predicted from neighbouring blocks.
 *
 * Build: cc -O2 -I<libjpeg-turbo source> -I<libjpeg-turbo build> jpegfixture.c <build>/libjpeg.a -o jpegfixture
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "jpeglib.h"

static unsigned char *read_file(const char *path, size_t expected)
{
  FILE *f = fopen(path, "rb");
  unsigned char *buf;
  if (!f) { perror(path); exit(1); }
  buf = malloc(expected);
  if (fread(buf, 1, expected, f) != expected) { fprintf(stderr, "short read\n"); exit(1); }
  fclose(f);
  return buf;
}

static int clamp(double v)
{
  int i = (int)(v + 0.5);
  return i < 0 ? 0 : i > 255 ? 255 : i;
}

static void encode_cmyk(int ycck, int w, int h, int q, const char *in, const char *out)
{
  struct jpeg_compress_struct c;
  struct jpeg_error_mgr err;
  unsigned char *pixels = read_file(in, (size_t)w * h * 4);
  FILE *f = fopen(out, "wb");
  JSAMPROW row;

  c.err = jpeg_std_error(&err);
  jpeg_create_compress(&c);
  jpeg_stdio_dest(&c, f);
  c.image_width = w;
  c.image_height = h;
  c.input_components = 4;
  c.in_color_space = JCS_CMYK;
  jpeg_set_defaults(&c);
  jpeg_set_colorspace(&c, ycck ? JCS_YCCK : JCS_CMYK);
  jpeg_set_quality(&c, q, TRUE);
  jpeg_start_compress(&c, TRUE);
  while (c.next_scanline < c.image_height) {
    row = pixels + (size_t)c.next_scanline * w * 4;
    jpeg_write_scanlines(&c, &row, 1);
  }
  jpeg_finish_compress(&c);
  jpeg_destroy_compress(&c);
  fclose(f);
  free(pixels);
}

static void encode_raw(int w, int h, int q, const char *in, const char *out, const char *sampling)
{
  struct jpeg_compress_struct c;
  struct jpeg_error_mgr err;
  unsigned char *rgb = read_file(in, (size_t)w * h * 3);
  FILE *f = fopen(out, "wb");
  int hs[3], vs[3], hmax = 0, vmax = 0, ci, x, y;
  unsigned char *planes[3];
  int pw[3], ph[3];

  if (sscanf(sampling, "%dx%d,%dx%d,%dx%d", &hs[0], &vs[0], &hs[1], &vs[1], &hs[2], &vs[2]) != 6) {
    fprintf(stderr, "bad sampling\n");
    exit(1);
  }
  for (ci = 0; ci < 3; ci++) {
    if (hs[ci] > hmax) hmax = hs[ci];
    if (vs[ci] > vmax) vmax = vs[ci];
  }

  c.err = jpeg_std_error(&err);
  jpeg_create_compress(&c);
  jpeg_stdio_dest(&c, f);
  c.image_width = w;
  c.image_height = h;
  c.input_components = 3;
  c.in_color_space = JCS_YCbCr;
  jpeg_set_defaults(&c);
  jpeg_set_quality(&c, q, TRUE);
  c.raw_data_in = TRUE;
  for (ci = 0; ci < 3; ci++) {
    c.comp_info[ci].h_samp_factor = hs[ci];
    c.comp_info[ci].v_samp_factor = vs[ci];
  }

  /* Component planes padded to whole MCU rows and columns. */
  for (ci = 0; ci < 3; ci++) {
    int mcus_x = (w + 8 * hmax - 1) / (8 * hmax);
    int mcus_y = (h + 8 * vmax - 1) / (8 * vmax);
    pw[ci] = mcus_x * hs[ci] * 8;
    ph[ci] = mcus_y * vs[ci] * 8;
    planes[ci] = malloc((size_t)pw[ci] * ph[ci]);
    for (y = 0; y < ph[ci]; y++) {
      for (x = 0; x < pw[ci]; x++) {
        /* source pixel nearest to the centre of this sample, clamped to the image */
        int sx = (int)(((x + 0.5) * hmax) / hs[ci]);
        int sy = (int)(((y + 0.5) * vmax) / vs[ci]);
        const unsigned char *p;
        double r, g, b, v;
        if (sx >= w) sx = w - 1;
        if (sy >= h) sy = h - 1;
        p = rgb + ((size_t)sy * w + sx) * 3;
        r = p[0]; g = p[1]; b = p[2];
        if (ci == 0) v = 0.299 * r + 0.587 * g + 0.114 * b;
        else if (ci == 1) v = -0.168736 * r - 0.331264 * g + 0.5 * b + 128;
        else v = 0.5 * r - 0.418688 * g - 0.081312 * b + 128;
        planes[ci][(size_t)y * pw[ci] + x] = (unsigned char)clamp(v);
      }
    }
  }

  jpeg_start_compress(&c, TRUE);
  {
    JSAMPROW rows[3][32];
    JSAMPARRAY arrays[3];
    int base = 0;
    while (c.next_scanline < c.image_height) {
      for (ci = 0; ci < 3; ci++) {
        int n = vs[ci] * 8, i;
        int start = base / vmax * vs[ci];
        for (i = 0; i < n; i++) rows[ci][i] = planes[ci] + (size_t)(start + i) * pw[ci];
        arrays[ci] = rows[ci];
      }
      jpeg_write_raw_data(&c, arrays, vmax * 8);
      base += vmax * 8;
    }
  }
  jpeg_finish_compress(&c);
  jpeg_destroy_compress(&c);
  fclose(f);
  for (ci = 0; ci < 3; ci++) free(planes[ci]);
  free(rgb);
}

static void decode_rgba(const char *in, const char *out)
{
  struct jpeg_decompress_struct d;
  struct jpeg_error_mgr err;
  FILE *src = fopen(in, "rb");
  FILE *dst = fopen(out, "wb");
  unsigned char *row;

  if (!src || !dst) { perror("decode"); exit(1); }
  d.err = jpeg_std_error(&err);
  jpeg_create_decompress(&d);
  jpeg_stdio_src(&d, src);
  jpeg_read_header(&d, TRUE);
  d.out_color_space = JCS_EXT_RGBA;
  d.do_block_smoothing = FALSE;
  jpeg_start_decompress(&d);
  row = malloc((size_t)d.output_width * 4);
  while (d.output_scanline < d.output_height) {
    jpeg_read_scanlines(&d, &row, 1);
    fwrite(row, 1, (size_t)d.output_width * 4, dst);
  }
  jpeg_finish_decompress(&d);
  jpeg_destroy_decompress(&d);
  free(row);
  fclose(src);
  fclose(dst);
}

int main(int argc, char **argv)
{
  if (argc == 4 && !strcmp(argv[1], "decode")) {
    decode_rgba(argv[2], argv[3]);
    return 0;
  }
  if (argc < 7) {
    fprintf(stderr, "usage: jpegfixture cmyk|ycck|raw w h quality in out [sampling] | decode in.jpg out.rgba\n");
    return 1;
  }
  if (!strcmp(argv[1], "raw")) {
    if (argc < 8) { fprintf(stderr, "raw needs sampling\n"); return 1; }
    encode_raw(atoi(argv[2]), atoi(argv[3]), atoi(argv[4]), argv[5], argv[6], argv[7]);
  } else {
    encode_cmyk(!strcmp(argv[1], "ycck"), atoi(argv[2]), atoi(argv[3]), atoi(argv[4]), argv[5], argv[6]);
  }
  return 0;
}
