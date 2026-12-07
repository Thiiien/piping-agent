"""
pdf_ocr.py - Automatic hybrid PDF inspector and OCR extractor for piping isometric drawings.
Uses Firecrawl pdf-inspector for Tier 1 triage and native text extraction,
and RapidOCR (288 DPI) with contrast boost + rotated piping-ROI recovery for faint SHX strokes.
"""
import sys
import os
import re
import json
import math

try:
    import pypdfium2_raw
    pdfium_dir = os.path.dirname(pypdfium2_raw.__file__)
    dll_path = os.path.join(pdfium_dir, "pdfium.dll")
    if os.path.exists(dll_path):
        os.environ.setdefault("PDFIUM_LIB_PATH", dll_path)
except Exception:
    pass

try:
    import pdf_inspector
    HAS_PDF_INSPECTOR = True
except ImportError:
    HAS_PDF_INSPECTOR = False


def _render_page_pil(pdf_path, page_num, scale=4.0):
    try:
        import pypdfium2 as pdfium
        pdf = pdfium.PdfDocument(pdf_path)
        if page_num >= len(pdf):
            return None, 0.0, 0.0
        page = pdf[page_num]
        pdf_w, pdf_h = page.get_size()
        pil_image = page.render(scale=scale).to_pil()
        return pil_image, float(pdf_w), float(pdf_h)
    except ImportError:
        import pymupdf
        doc = pymupdf.open(pdf_path)
        if page_num >= len(doc):
            return None, 0.0, 0.0
        page = doc[page_num]
        pdf_w, pdf_h = page.rect.width, page.rect.height
        pix = page.get_pixmap(dpi=int(round(72.0 * scale)))
        from PIL import Image
        pil_image = Image.frombytes("RGB", [pix.width, pix.height], pix.samples)
        return pil_image, float(pdf_w), float(pdf_h)


def _box_to_entity(box, text, score, handle, scale_x, scale_y, pdf_h):
    pts_pdf = [(p[0] * scale_x, pdf_h - (p[1] * scale_y)) for p in box]
    min_x = min(p[0] for p in pts_pdf)
    max_x = max(p[0] for p in pts_pdf)
    min_y = min(p[1] for p in pts_pdf)
    max_y = max(p[1] for p in pts_pdf)
    w = max(5.0, max_x - min_x)
    h = max(5.0, max_y - min_y)

    dx = (box[1][0] - box[0][0]) * scale_x
    dy = -(box[1][1] - box[0][1]) * scale_y
    baseline_len = math.sqrt(dx * dx + dy * dy)
    sx = (box[3][0] - box[0][0]) * scale_x
    sy = -(box[3][1] - box[0][1]) * scale_y
    side_len = math.sqrt(sx * sx + sy * sy)

    if h > w * 1.25 and side_len > baseline_len:
        rotation = 90.0
    elif baseline_len > 1.0:
        rotation = (math.degrees(math.atan2(dy, dx)) + 360.0) % 360.0
    else:
        rotation = 0.0

    return {
        'handle': handle,
        'text': text,
        'x': round(min_x, 2),
        'y': round(min_y, 2),
        'width': round(w, 2),
        'height': round(h, 2),
        'rotation': round(rotation, 1),
        'score': round(float(score), 4)
    }


def _inv_rotate_box(box, rot_angle_deg, rot_w, rot_h, crop_w, crop_h, cx0, cy0):
    rad = math.radians(rot_angle_deg)
    c, s = math.cos(rad), math.sin(rad)
    out = []
    for xr, yr in box:
        dx = xr - rot_w / 2.0
        dy = yr - rot_h / 2.0
        ux = dx * c - dy * s
        uy = dx * s + dy * c
        xc = ux + crop_w / 2.0
        yc = uy + crop_h / 2.0
        out.append([cx0 + xc, cy0 + yc])
    return out


def run_ocr(pdf_path, out_json_path, page_num=0):
    # Tier 1: Check with pdf-inspector if available
    if HAS_PDF_INSPECTOR:
        try:
            classification = pdf_inspector.classify_pdf(pdf_path)
            print(f"[pdf-inspector] Classification: {classification}")
            if classification.pdf_type in ('text_based', 'mixed') and classification.confidence > 0.6:
                text_items = pdf_inspector.extract_text_with_positions(pdf_path)
                has_bom = any("MATERIALS" in (item.text or "").upper() or "PIPING" in (item.text or "").upper() for item in text_items)
                has_digits = sum(1 for item in text_items if any(c.isdigit() for c in (item.text or "")))
                if len(text_items) >= 80 and (has_bom or has_digits >= 20):
                    entities = []
                    for i, item in enumerate(text_items):
                        if getattr(item, 'page', 1) != page_num + 1:
                            continue
                        t = (item.text or "").strip()
                        if not t:
                            continue
                        entities.append({
                            'handle': f'NAT{i+1:04X}',
                            'text': t,
                            'x': round(item.x, 2),
                            'y': round(item.y, 2),
                            'width': round(getattr(item, 'width', 15.0), 2),
                            'height': round(getattr(item, 'height', 10.0), 2),
                            'rotation': round(getattr(item, 'rotation', 0.0), 1),
                            'score': 1.0
                        })
                    if len(entities) >= 50:
                        os.makedirs(os.path.dirname(os.path.abspath(out_json_path)), exist_ok=True)
                        with open(out_json_path, 'w', encoding='utf-8') as f:
                            json.dump(entities, f, indent=2, ensure_ascii=False)
                        print(f"[pdf-inspector] Extracted {len(entities)} native text entities -> {out_json_path}")
                        return True
        except Exception as ex:
            print(f"[pdf-inspector] Fallback to OCR due to: {ex}")

    # Tier 2: Vector-stroked SHX or Image-based: render at 3x (~216 dpi) for sharp BOM/CutPiece strips + 2.5x rotated piping passes
    from rapidocr_onnxruntime import RapidOCR
    from PIL import Image, ImageFilter
    import numpy as np

    pil_image, pdf_w, pdf_h = _render_page_pil(pdf_path, page_num, scale=3.0)
    if pil_image is None:
        print(f"Page {page_num} out of range for {pdf_path}")
        return False

    img_w, img_h = pil_image.size
    gray = np.array(pil_image.convert('L'))
    # Stretch contrast on faint vector strokes without fattening anti-aliased halos (prevents 1/2" merging into 12")
    enh = np.clip((gray.astype(np.float32) - 140.0) * (255.0 / 100.0), 0, 255).astype(np.uint8)
    enh_rgb = np.stack([enh] * 3, axis=-1)

    ocr = RapidOCR()
    result, _ = ocr(enh_rgb, use_cls=False)

    scale_x = pdf_w / float(img_w)
    scale_y = pdf_h / float(img_h)

    entities = []
    seen = []

    def _add_if_new(box, text, score, min_score=0.0, numeric_only_mode=False):
        t = str(text).strip()
        if not t or float(score) < min_score:
            return None
        ent = _box_to_entity(box, t, score, f'OCR{len(entities)+1:04X}', scale_x, scale_y, pdf_h)
        ex1, ey1, ex2, ey2 = ent['x'], ent['y'], ent['x'] + ent['width'], ent['y'] + ent['height']
        cx, cy = (ex1 + ex2) / 2.0, (ey1 + ey2) / 2.0
        key = re.sub(r'\s+', '', t).upper()
        is_alpha_num = any(ch.isalpha() for ch in key) and (any(ch.isdigit() for ch in key) or '/' in key or '-' in key)
        replace_idx = None
        for idx, (sx1, sy1, sx2, sy2, sk, s_score) in enumerate(seen):
            scx, scy = (sx1 + sx2) / 2.0, (sy1 + sy2) / 2.0
            overlap_box = min(ex2, sx2) > max(ex1, sx1) - 1.5 and min(ey2, sy2) > max(ey1, sy1) - 1.0
            strict_overlap = min(ex2, sx2) > max(ex1, sx1) + 1.0 and min(ey2, sy2) > max(ey1, sy1) + 1.0
            near_center = abs(cx - scx) < 12.0 and abs(cy - scy) < 5.5
            very_close = abs(cx - scx) < 7.0 and abs(cy - scy) < 4.5
            same_or_sub = (key == sk or key in sk or sk in key)
            same_line_fuller = (overlap_box or near_center) and abs(cy - scy) < 5.5 and len(key) >= len(sk) + 4 and float(score) >= 0.50 and (sk in key or key[:3] == sk[:3] or abs(ex1 - sx1) < 10.0)
            dup_match = ((overlap_box or near_center) and same_or_sub) or ((overlap_box or very_close) and key.isdigit() and sk.isdigit()) or same_line_fuller
            if dup_match:
                if same_line_fuller or (key.isdigit() and sk.isdigit() and float(score) > s_score + 0.04) or (len(key) > len(sk) + 2 and float(score) >= s_score - 0.05):
                    replace_idx = idx
                    break
                return None
            # Không nhận con số 1-2 chữ số đè lên bên trong hộp chữ-số spec gọn (như "30" từ "S3B1"), nhưng không chặn kích thước 3-4 chữ số hay đè AABB chéo lớn
            if len(key) <= 2 and strict_overlap and key.isdigit() and min(sx2 - sx1, sy2 - sy1) <= 22.0 and any(ch.isalpha() or ch in '/-"' for ch in sk):
                return None
            if is_alpha_num and strict_overlap and min(ex2 - ex1, ey2 - ey1) <= 22.0 and sk.isdigit() and len(sk) <= 2 and float(score) >= 0.50:
                replace_idx = idx
                break
        if replace_idx is not None:
            ent['handle'] = entities[replace_idx]['handle']
            entities[replace_idx] = ent
            seen[replace_idx] = (ex1, ey1, ex2, ey2, key, float(score))
            return ent
        entities.append(ent)
        seen.append((ex1, ey1, ex2, ey2, key, float(score)))
        return ent

    if result:
        for box, text, score in result:
            _add_if_new(box, text, score)

    # Tier 2a: Focused tiled/upscaled horizontal strips on BOM / CUT tables so DBNet does not downscale tall columns
    bom_headers = [
        e for e in entities
        if 'BILL OF' in e['text'].upper() or 'MATERIALS' in e['text'].upper() or 'PARTS LIST' in e['text'].upper()
        or 'CUT PIECE' in e['text'].upper() or 'CUT PIPE' in e['text'].upper()
        or 'PIECE NO' in e['text'].upper()
        or ('DESCRIPTION' in e['text'].upper() and e['x'] > pdf_w * 0.50)
        or ('DISCRIPTION' in e['text'].upper() and e['x'] > pdf_w * 0.50)
    ]
    bom_regions = []
    has_right_bom = any(h['x'] > pdf_w * 0.65 and h['y'] > pdf_h * 0.25 for h in bom_headers)
    if has_right_bom:
        rx0 = int(img_w * 0.66)
        bom_regions.extend([
            (rx0, 0, img_w, int(img_h * 0.30), 1.5),
            (rx0, int(img_h * 0.26), img_w, int(img_h * 0.56), 1.5),
            (rx0, int(img_h * 0.52), img_w, int(img_h * 0.78), 1.5),
        ])
    for h in bom_headers:
        if has_right_bom and h['x'] >= pdf_w * 0.65 and h['y'] >= pdf_h * 0.22:
            continue
        if h['y'] < pdf_h * 0.40 or h['x'] < pdf_w * 0.65:
            hx_img = int((h['x'] / pdf_w) * img_w)
            hy_img_top = max(0, int(((pdf_h - (h['y'] + h['height'])) / pdf_h) * img_h) - 12)
            hy_img_bot = min(img_h, hy_img_top + int(img_h * 0.28))
            bx0 = max(0, hx_img - int(img_w * 0.16))
            bx1 = min(img_w, hx_img + int(img_w * 0.16))
            bom_regions.append((bx0, hy_img_top, bx1, hy_img_bot, 1.5))
    for bx0, by0, bx1, by1, zoom in bom_regions:
        if bx1 - bx0 < 20 or by1 - by0 < 20:
            continue
        bom_arr = enh[by0:by1, bx0:bx1]
        if zoom > 1.01:
            bom_pil = Image.fromarray(bom_arr).resize((int(bom_arr.shape[1] * zoom), int(bom_arr.shape[0] * zoom)), Image.Resampling.BILINEAR)
            bom_arr = np.array(bom_pil)
        res_bom, _ = ocr(np.stack([bom_arr] * 3, axis=-1), use_cls=False)
        if res_bom:
            s_fac = 1.0 / zoom
            for box, text, score in res_bom:
                full_box = [[p[0] * s_fac + bx0, p[1] * s_fac + by0] for p in box]
                _add_if_new(full_box, text, score, min_score=0.40)

    # Tier 2b: Crisp rotated passes (-90, 90, -30, 30) on piping canvas (~2.4x so '602'/'601' stay sharp under ~75s total)
    cx0, cy0 = 0, int(img_h * 0.04)
    cx1, cy1 = int(img_w * 0.72), int(img_h * 0.92)
    rot_scale = 0.80
    crisp_crop = Image.fromarray(enh).crop((cx0, cy0, cx1, cy1))
    cw, ch = crisp_crop.size
    crisp_rot_src = crisp_crop.resize((max(32, int(cw * rot_scale)), max(32, int(ch * rot_scale))), Image.Resampling.BILINEAR)
    sw, sh = crisp_rot_src.size

    def _run_rotated_pass(src_img, angles, src_scale=1.0, numeric_only=False, origin_x=cx0, origin_y=cy0):
        sc_w, sc_h = src_img.size
        for ang in angles:
            rot = src_img if ang == 0 else src_img.rotate(ang, expand=True, fillcolor=255)
            rw, rh = rot.size
            res_r, _ = ocr(np.stack([np.array(rot)] * 3, axis=-1), use_cls=False)
            if not res_r:
                continue
            for box, text, score in res_r:
                txt_s = str(text).strip()
                if numeric_only and not re.fullmatch(r'\d{2,4}', txt_s):
                    continue
                if ang == 0:
                    full_box = [[p[0] / src_scale + origin_x, p[1] / src_scale + origin_y] for p in box]
                else:
                    unrot = _inv_rotate_box(box, ang, rw, rh, sc_w, sc_h, 0.0, 0.0)
                    full_box = [[p[0] / src_scale + origin_x, p[1] / src_scale + origin_y] for p in unrot]
                ent = _box_to_entity(full_box, txt_s, score, 'TMP', scale_x, scale_y, pdf_h)
                if ang == 0 and ent['height'] > ent['width'] * 1.2:
                    continue
                if ang in (-30, 30) and ent['height'] > ent['width'] * 1.25:
                    continue
                _add_if_new(full_box, text, score, min_score=0.45, numeric_only_mode=numeric_only)

    _run_rotated_pass(crisp_rot_src, (-90, 90, -30, 30), src_scale=rot_scale)
    piping_dims = [
        e for e in entities
        if e['x'] < pdf_w * 0.72 and pdf_h * 0.16 < e['y'] < pdf_h * 0.92
        and re.fullmatch(r'[1-9]\d{1,3}', e['text'].strip())
    ]
    if len(piping_dims) < 4:
        # Bản vẽ nét quá mảnh (< 4 kích thước trong vùng vẽ): tăng nét MinFilter(3) ở 0/-90/90 toàn vùng và lưới 2x2 chồng lấn cho góc nghiêng ±30°
        bold_full = crisp_crop.filter(ImageFilter.MinFilter(3))
        bold_scaled = crisp_rot_src.filter(ImageFilter.MinFilter(3))
        _run_rotated_pass(bold_scaled, (-90, 90, 0), src_scale=rot_scale, numeric_only=True)
        for ty in (0, 1):
            for tx in (0, 1):
                tx0 = int(cw * (0.40 * tx))
                ty0 = int(ch * (0.40 * ty))
                tx1 = min(cw, int(cw * (0.60 + 0.40 * tx)))
                ty1 = min(ch, int(ch * (0.60 + 0.40 * ty)))
                tile = bold_full.crop((tx0, ty0, tx1, ty1))
                if float(np.mean(np.array(tile) < 220)) < 0.001:
                    continue
                _run_rotated_pass(tile, (-30, 30), src_scale=1.0, numeric_only=True, origin_x=cx0 + tx0, origin_y=cy0 + ty0)

    if not entities:
        with open(out_json_path, 'w', encoding='utf-8') as f:
            json.dump([], f)
        print(f"No OCR text found in {pdf_path}")
        return True

    os.makedirs(os.path.dirname(os.path.abspath(out_json_path)), exist_ok=True)
    with open(out_json_path, 'w', encoding='utf-8') as f:
        json.dump(entities, f, indent=2, ensure_ascii=False)

    print(f"Extracted {len(entities)} OCR entities from {pdf_path} -> {out_json_path}")
    return True


def render_pid_pages(pdf_path, out_manifest_path, out_dir, pages_arg="", scale=2.5, tiles="2x2", run_ocr_pages_arg="", legend_page=0):
    os.makedirs(out_dir, exist_ok=True)
    pages = [int(p.strip()) for p in pages_arg.split(',') if p.strip().isdigit()]
    ocr_pages = set(int(p.strip()) for p in run_ocr_pages_arg.split(',') if p.strip().isdigit())
    do_tiles = tiles.lower() == "2x2"

    ocr_engine = None
    if ocr_pages:
        try:
            from rapidocr_onnxruntime import RapidOCR
            ocr_engine = RapidOCR()
        except Exception:
            ocr_engine = None

    manifest = {
        "pdf_path": pdf_path,
        "legend_image": None,
        "pages": []
    }

    if legend_page and legend_page > 0:
        leg_img, _, _ = _render_page_pil(pdf_path, legend_page - 1, scale=min(2.0, scale))
        if leg_img is not None:
            leg_path = os.path.join(out_dir, f"legend_p{legend_page:03d}.png")
            leg_img.save(leg_path, format="PNG")
            manifest["legend_image"] = leg_path

    for page_num in pages:
        pil_img, pdf_w, pdf_h = _render_page_pil(pdf_path, page_num - 1, scale=scale)
        if pil_img is None:
            continue

        full_path = os.path.join(out_dir, f"page_{page_num:03d}_full.png")
        pil_img.save(full_path, format="PNG")

        ocr_text = ""
        if page_num in ocr_pages and ocr_engine is not None:
            try:
                import numpy as np
                res, _ = ocr_engine(np.array(pil_img))
                if res:
                    ocr_text = "\n".join(str(r[1]).strip() for r in res if len(r) >= 2 and str(r[1]).strip())
            except Exception:
                ocr_text = ""

        tile_entries = []
        if do_tiles:
            w, h = pil_img.size
            spans = [(0.0, 0.56), (0.44, 1.0)]
            for ry, (y0, y1) in enumerate(spans):
                for rx, (x0, x1) in enumerate(spans):
                    px0 = int(round(w * x0))
                    py0 = int(round(h * y0))
                    px1 = int(round(w * x1))
                    py1 = int(round(h * y1))
                    tile_img = pil_img.crop((px0, py0, px1, py1))
                    tile_path = os.path.join(out_dir, f"page_{page_num:03d}_r{ry}c{rx}.png")
                    tile_img.save(tile_path, format="PNG")
                    tile_entries.append({
                        "label": f"R{ry+1}C{rx+1}",
                        "image_path": tile_path,
                        "x0": x0, "y0": y0, "x1": x1, "y1": y1
                    })
        else:
            tile_entries.append({
                "label": "FULL",
                "image_path": full_path,
                "x0": 0.0, "y0": 0.0, "x1": 1.0, "y1": 1.0
            })

        manifest["pages"].append({
            "page_number": page_num,
            "width_pt": pdf_w,
            "height_pt": pdf_h,
            "full_image": full_path,
            "ocr_text": ocr_text,
            "tiles": tile_entries
        })

    os.makedirs(os.path.dirname(os.path.abspath(out_manifest_path)), exist_ok=True)
    with open(out_manifest_path, 'w', encoding='utf-8') as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
    print(f"Rendered {len(manifest['pages'])} P&ID pages -> {out_manifest_path}")
    return True


if __name__ == '__main__':
    if len(sys.argv) >= 5 and sys.argv[1] == '--render-pid':
        import argparse
        parser = argparse.ArgumentParser()
        parser.add_argument('pdf_path')
        parser.add_argument('manifest_path')
        parser.add_argument('out_dir')
        parser.add_argument('--pages', default='')
        parser.add_argument('--scale', type=float, default=2.5)
        parser.add_argument('--tiles', default='2x2')
        parser.add_argument('--ocr-pages', default='')
        parser.add_argument('--legend-page', type=int, default=0)
        args = parser.parse_args(sys.argv[2:])
        ok = render_pid_pages(args.pdf_path, args.manifest_path, args.out_dir, args.pages, args.scale, args.tiles, args.ocr_pages, args.legend_page)
        sys.exit(0 if ok else 1)

    if len(sys.argv) < 3:
        print("Usage: python pdf_ocr.py <input.pdf> <output.ocr.json> [page_num]")
        sys.exit(1)
    pdf_in = sys.argv[1]
    json_out = sys.argv[2]
    page = int(sys.argv[3]) if len(sys.argv) > 3 else 0
    ok = run_ocr(pdf_in, json_out, page)
    sys.exit(0 if ok else 1)
