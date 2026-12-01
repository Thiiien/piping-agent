# ADR-0054: Quét Bất Biến Kiểu Chữ/Mẫu PDF & Phân Bổ Chuỗi Thẳng Hàng Theo Neo

- **Ngày:** 2026-12-01
- **Trạng thái:** Đã triển khai & Xác minh (Passed cold OCR trên `CONTAINER 1`, `PDF/LIN-*`, `335-PA-286`, `DWG`)
- **Ngữ cảnh:**
  Việc tinh chỉnh tham số OCR cố định cho từng mẫu PDF (ví dụ tối ưu `LIN-150A` có nét đậm) từng gây hồi quy trên các bản SHX nét mảnh họ `CONTAINER 1` (`2_-GN2-005-S3B1-N-1_SH3-Model.pdf`, `0.5_T-GHe-001`, `10_-GN2-040`) và ngược lại:
  1. Ở pass OCR xoay nghiêng `2.4x` với ngưỡng kéo trắng cứng `(gray - 140)`, nét đơn mảnh SHX bị đứt ký tự (`1/4"` thành `/4"`), số đứng `252` bị đọc lệch thành `167`, còn chữ spec dọc ống (`S3B1`) bị vỡ nét thành số giả `30`.
  2. Trên `IsoGraph`, hàm chia chuỗi thẳng hàng `collinear_span_proportional` dừng hoàn toàn khi `withDims.Count != 1`, nên chỉ cần 1 số nhiễu nhỏ (`30`) rơi vào một đoạn con của ống góp `2"` (`538 mm`), đoạn cuối sẽ về `0 mm` (kéo nhánh `PSV` sập thẳng về góc neo phải `E=3053`). Ngay cả khi `ReconcileChain` đã loại `30` theo ràng buộc neo `538`, tọa độ nút và phân bổ tỷ lệ vẫn không được cập nhật lại (đồng thời neo nằm sau đoạn đứng `Up` không đổi `E, N` chưa truyền ngược ràng buộc `E, N` cho chuỗi ngang).
  3. Gán `DN` cho nhánh rẽ phụ thuộc nhãn chữ đơn lẻ gần nhất khiến một nhánh rõ ràng có gốc `1"X1/4" NS`, đầu cuối `PRESSURE GAUGE 1/4"MNPT` và mảnh cắt `326MM 1/4"` bị biến thành `DN15` khi chữ `1/4"` bị OCR mất `'1'`.
  4. `IsoBom.ReadCallouts` tách 2 hộp sát nhau cho cùng `Item=8` về cùng `Target`, sinh 2 mặt bích trùng, còn `BuildPlan` giữ cả đoạn tổng và đoạn con chồng tọa độ.

- **Quyết định (Bất biến đa mẫu & đa kiểu chữ):**
  1. **Adaptive Multi-Pass OCR trong `tools/pdf_ocr.py` (không dùng ngưỡng cứng cho 1 font):**
     - Với **Vector PDF chuẩn**, `IsoPdfReader` và `pdf-inspector` ưu tiên trích xuất text vector gốc, hoàn toàn độc lập với OCR.
     - Với **SHX / Scan PDF**, pass sắc nét giữ nguyên chuẩn `(gray - 140.0) * (255.0 / 100.0)` và `rot_scale = 0.80` để bảo toàn nhãn đứng (`117`, `73`, `<5>`) khỏi bị mất khi DBNet nén canvas A3; nếu pass này thu được `< 4` kích thước đường ống (`piping_dims`), mới bật pass tăng nét `MinFilter(3)` trên **lưới 2x2 ô chồng lấn tỷ lệ gốc (`src_scale = 1.0`)** để bắt lại các kích thước nhỏ/mảnh gần đường gióng (như `917` trên `10_-GN2-040`).
     - Chặn chỉ các mảnh 1–2 chữ số đọc sai (`len(key) <= 2`) nằm gọn trong hộp chữ-số spec gọn (`min(width, height) <= 22 pt`), tuyệt đối không chặn số kích thước 3–4 chữ số khi hộp bao chồng AABB của nhãn tuyến xoay chéo.
  2. **Bất biến đồ thị trong `IsoGraph` (miễn nhiễm với sai số OCR cục bộ trên mọi mẫu PDF):**
     - **Phân bổ chuỗi thẳng hàng đa điều kiện & tái phân bổ theo neo**: Cho phép `TryDistributeCollinearSpan` chạy trước và ngay sau `ReconcileChain` (kèm `allowUnassigned: false` để số nhiễu bị loại như `30` không bị nạp lại); đồng thời khóa nhánh con `ShiftVisitedSubtree` bằng `IsPlanLocked` thay vì khóa neo chỉ có `Z` (`HasPlan == false`) hoặc điểm không gắn nút.
     - **Branch DN Consensus (dừng tại fitting đổi cỡ)**: Hợp nhất cỡ `Dn2` của `Olet/Weld Connector` (khớp cặp `(Dn, Dn2)` thay vì gán chéo nhãn van `3/4"x1/2"`) + phục hồi phân số cắt cụt (`^/(2|4|8)"?$`) qua `ApplyBranchDnConsensus` + kết hợp nhãn `Instrument` & `CutPiece` trong vùng cùng cỡ, luôn dừng tại fitting đổi cỡ (`Reducer` / van 2 cỡ).
  3. **Khử trùng lặp cấu kiện & lọc mảnh cắt (`IsoBom` + `BuildPlan`)**: Gộp callout trùng `(Item, Target)` (`<= 6 pt`, `BoxAt <= 55 pt`) để tránh đúp `flange`/`Item=8`, lọc mảnh `CutPiece < 5.0 mm` (loại rác OCR `1 mm`), và chống đúp đoạn `Pipe` khi chia phụ kiện.

- **Cam kết kiểm chứng đa dạng PDF:**
  Mọi thay đổi ở luồng quét/dựng mô hình bắt buộc phải vượt qua kiểm thử OCR lạnh (xóa `.ocr.json` sinh lại từ đầu) đồng thời trên cả 3 họ bản vẽ trong `docs/dataTemplate/` (`CONTAINER 1`, `PDF/LIN-*`, `335-PA-286.pdf` + `DWG`) để khẳng định việc quét không phụ thuộc riêng một loại chữ hay mẫu PDF nào.
