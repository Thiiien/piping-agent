# ADR-0053: Symmetric Elbow Tangent Alignment & Vertical Cutback Offset Resolution

- **Ngày:** 2026-11-25
- **Trạng thái:** Đã phê duyệt & Triển khai
- **Ngữ cảnh:**
  Trên bản vẽ tubing isometric `0.5_T-AIR-001-S3H3-N_SH2-Model.pdf` phát hiện một chuỗi lỗi liên hoàn:
  1. Khi `GraphBuilder` co ngắn phần cắt co trên một đoạn quá ngắn (`seg-001` co về `t1 = 83.29 mm` nhưng đoạn nối `seg-003` vẫn giữ `t2 = 108.64 mm`), `BuildPlan` dựng cung xoay co theo bán kính hiệu dụng `tAvg = min(t1, t2)` nhưng giữ đầu ống bên kia ở `t2`, tạo khe hở `25.35 mm` giữa co và ống.
  2. Tam giác bù góc đứng `20°` (`CUTBACK TO 19.97°`, chênh cao độ `EL +976 -> +1196`) khi OCR đọc thiếu ký tự `V` bị rơi xuống fallback `isNear45` nằm ngang, kéo theo sai lệch cao độ `> 400 mm`, đẩy van đầu tuyến ra ngoài đầu hở.
  3. Nét chữ xám mảnh xoay `±30°`/`90°` trên PDF SHX bị RapidOCR toàn trang bỏ sót hoặc đọc ngược số (`108 -> 801`) và gán nhầm tổng Cut Piece cho từng đoạn con đã tách qua côn thu.

- **Quyết định:**
  1. **Khớp tiếp tuyến co đối xứng (`BuildPlan.FromModel`)**: Khi hai đầu co có `t1 != t2`, dùng chung `TangentA = corner + d1 * tAvg`, `TangentB = corner + d2 * tAvg` và kéo đầu `PipeItem` ở phía lớn hơn chạm khít điểm tiếp tuyến `tAvg`.
  2. **Giải tam giác bù góc đứng & bảo vệ tỷ lệ Cut Piece (`IsoGraph`)**: Kết hợp nhận diện nhãn góc kèm `CUTBACK` hoặc hiệu hai cao độ `ΔEL` ở hai đầu đoạn `Skew`, hợp nhất các đoạn `Skew` thẳng hàng, chia tỷ lệ kích thước cho các nhánh đã tách tại côn thu `1/2"x1/4"`, và bỏ qua `CutPiece` lệch quá ngưỡng scale thực tế hoặc mâu thuẫn với ràng buộc cao độ `EL`.
  3. **OCR tăng tương phản & xoay vùng ống (`pdf_ocr.py`, `IsoPdfReader`, `IsoBom`)**: Tiền xử lý tăng đậm nét xám SHX + xoay vùng ống (`-90°`, `0°`, `-30°`, `30°`), loại trùng lặp chồng vùng/lật ngược, và bổ sung phân loại `FILTER` (`strainer`) + `REDUCING UNION` (`reducer`) trong BOM.

- **Hệ quả:**
  - Mọi co khi bị thu bán kính không bao giờ tạo khe hở với đoạn ống nối tiếp.
  - Tăng độ tin cậy đọc kích thước SHX xoay góc nghiêng mà không phá vỡ tốc độ với các bản PDF đã đủ text dim.
