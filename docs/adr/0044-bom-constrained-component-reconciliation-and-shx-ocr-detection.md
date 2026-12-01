# ADR 0044: BOM-Constrained Component Reconciliation and Intrinsic SHX Vector OCR Detection

## Bối cảnh (Context)
Trong quá trình xử lý bản vẽ đẳng cự đường ống (`docs/dataTemplate/PDF-20261118T082333Z-1-001/PDF/LIN-25A-1147-02.pdf`), hệ thống gặp hiện tượng thoái lui (regression):
1. **Bản vẽ bị bịa phụ kiện (Component Hallucination)**: Tuyến ống thực tế chỉ gồm ống thẳng DN 25 và 6 co 90°, bảng kê BOM chỉ có ống và co. Tuy nhiên hệ thống lại tự động sinh thêm 1 van giả `V-001` và 1 mặt bích giả `FLG-002`, cắt đứt tuyến ống và tạo hình học sai lệch.
2. **Yêu cầu cốt lõi của người dùng**:
   - Kiểm tra toàn bộ logic xem có chỗ nào bị hard-code hay không.
   - Giải quyết triệt để nguyên nhân gốc rễ, đảm bảo bản vẽ này chạy đúng nhưng không làm hỏng bản vẽ khác (`LIN-150A`, `0.5_T-AIR-001`, ...).

## Phân tích Nguyên nhân Gốc rễ (Root Causes)

### 1. Điều kiện kích hoạt OCR bị phụ thuộc ngưỡng cứng (Brittle Font Threshold)
- Trong `IsoPdfReader.cs`, hàm `ShouldAutoOcr` kiểm tra xem bản vẽ có phải dạng chữ nét vẽ (AutoCAD SHX vector) để chạy OCR hay không. Logic cũ kiểm tra `textCount < 50`.
- Trên bản vẽ `LIN-25A-1147-02.pdf`, khung tên chứa các chữ tiếng Hàn dạng phông hệ thống (TrueType font), làm cho `textCount == 70`. Do $70 > 50$, hệ thống bỏ qua bước OCR.
- Toàn bộ số đo kích thước đường ống và bảng kê vật tư BOM (vốn là nét vẽ vector SHX) không được số hóa, dẫn đến `r.Bom` trống rỗng.

### 2. Suy diễn khe hở không ràng buộc với BOM (Unconstrained Gap Inference)
- Khi đường kích thước hoặc chữ chú thích cắt ngang ống, CAD tạo một khoảng ngắt nét (bridged gap).
- Trong `IsoGraph.InferBridgedComponents`, chỉ có đối tượng côn thu `reducer` được kiểm tra BOM. Đối với van (`valve`) và mặt bích (`flange`), mã nguồn thiếu điều kiện kiểm tra `r.Bom`.
- Hơn nữa, `SymbolClassifier.ClassifyBridged` trước đây khi không thấy hình thang côn thu hay nét bích đôi thì mặc định trả về `DefaultValve`.
- Khi khoảng ngắt kích thước không có ký hiệu van, bộ phân loại vẫn trả về van, và `InferBridgedComponents` tự động nhét van `V-001` vào mô hình dù BOM có **0 van và 0 bích**.

## Quyết định Thiết kế (Decisions)

### 1. Nhận diện Bản vẽ SHX Dựa trên Đặc trưng Nội tại (Intrinsic SHX Detection)
Trong `src/PipingAgent.Iso/IsoPdfReader.cs`:
- Không dùng ngưỡng cứng `textCount < 50`.
- Kiểm tra tính chất thực chất của bản vẽ CAD: nếu số lượng thực thể hình học lớn (`entities.Count > 500`) và tập text font nhúng không chứa bất kỳ số đo kích thước đường ống nào (`!hasNumericDims`), bản vẽ được xác định là AutoCAD SHX vector và tự động chạy OCR.

### 2. Đối soát Ràng buộc Tuyệt đối với BOM (BOM-Constrained Component Reconciliation)
Trong `src/PipingAgent.Iso/IsoGraph.cs`:
- BOM là cơ sở pháp lý và kỹ thuật cao nhất về chủng loại và số lượng phụ kiện trên bản vẽ (`BOM is Ground Truth`).
- Trong cả `InferBridgedComponents` (khe hở giữa 2 đoạn ống) và `InferTerminalComponents` (đầu hở của ống):
  - Nếu `r.Bom.Count > 0`: Hệ thống chỉ cho phép đặt cấu kiện nếu chủng loại đó tồn tại trong BOM (`bomCount > 0`) và số lượng cấu kiện đã đặt chưa vượt quá số lượng trong BOM (`placedCount < bomCount`).
  - Tuyệt đối không tự ý sinh van hoặc bích khi BOM không có.

### 3. Phân loại Ký hiệu Khe hở An toàn (Safe Gap Classification)
Trong `src/PipingAgent.Iso/SymbolClassifier.cs`:
- Nếu khe hở là khoảng trống xuyên qua chữ số hoặc đường gióng (không có nét ngang kép, nét hình nơ bowtie hay ty van), phân loại là `ComponentType = "none"`, `Confidence = 0.0`.
- Các khe hở này được nối thông liền mạch thành ống liên tục thay vì chèn van giả.

### 4. Đồng bộ Phân loại BOM Phụ kiện Nhánh Tubing
Trong `src/PipingAgent.Iso/IsoBom.cs`:
- Phân loại rõ ràng `BULKHEAD UNION` thành `bulkhead_union` và `PLUG` thành `plug` thay vì để sót thành `other`.
- Nhờ đó, các tuyến tubing như `0.5_T-AIR-001` tự động nhận diện đúng phụ kiện đầu bịt (`bulkhead_union` + `tube_plug`) mà vẫn thỏa mãn ràng buộc BOM một cách tổng quát, không cần hard-code.

## Kết quả Thực nghiệm & Kiểm chứng (Verification)
1. **`LIN-25A-1147-02.pdf`**:
   - Nhận diện đúng 100% BOM: Ống DN 25 (26.0 m), 6 Co 90° SR. 0 van, 0 bích.
   - BuildPlan tạo đúng 6 đoạn ống, 6 co 90°, **0 cấu kiện giả**. Trùng khớp hoàn toàn với bản vẽ thực tế.
2. **`LIN-150A-1123-01.pdf`**:
   - Dựng chính xác tuyến ống DN 200, 2 tê nhánh, 1 van cầu flanged globe valve, và 1 cặp bích.
3. **`0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`**:
   - Dựng chính xác van bi `MV-4102`, côn thu, tê, co uốn 45° và cụm Bulkhead Union + Tube Plug.
4. **Bộ kiểm thử tự động**:
   - Toàn bộ 367 unit tests trên cả 5 test project (`Architecture.Tests`, `Core.Tests`, `Dxf.Tests`, `Iso.Tests`, `Agent.Tests`) đều đạt 100% PASS.
