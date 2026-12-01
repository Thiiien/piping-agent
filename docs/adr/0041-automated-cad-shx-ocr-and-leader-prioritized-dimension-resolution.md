# ADR 0041: Automated CAD SHX Vector Text OCR and Leader-Prioritized Dimension Resolution

## Bối cảnh (Context)
Khi chuyển sang xử lý các bản vẽ isometric xuất từ AutoCAD như `LIN-150A-1123-01.pdf` (và các định dạng bản vẽ công nghiệp tương tự):
1. **Phông chữ AutoCAD SHX biến thành nét vẽ vector (Vectorized Text)**: Toàn bộ chữ số và ký tự trên bản vẽ (`romans.shx`, `simplex.shx`) bị phân rã thành hàng chục ngàn nét vector rời rạc. Đối tượng text stream của PDF có 0 ký tự phông chuẩn. Nếu không có OCR tự động, toàn bộ kích thước, cao độ, số hiệu đường ống đều bị bỏ sót.
2. **Khác biệt về góc xoay và hệ trục (Rotation Degrees)**: Kích thước trên bản vẽ isometric luôn chạy dọc theo các trục không gian ($30^\circ$, $90^\circ$, $150^\circ$, $330^\circ$). OCR thông thường chỉ đọc ngang ($0^\circ$). Cần trích xuất chính xác góc nghiêng `RotationDeg` từ véc-tơ đáy (baseline vector) của khung chữ trong hệ toạ độ PDF để ánh xạ đúng trục (`IsoAxis.East`, `IsoAxis.North`, `IsoAxis.Up`).
3. **Đường dóng chỉ thị (Leader Lines) vs Vạch phân cách (Witness Lines)**: Trong các bản vẽ mật độ cao, một con số ghi kích thước có thể có đường dóng chỉ thị (leader) trỏ đến một đường gióng kích thước ở xa, trong khi ngay sát con số lại có vạch phân cách (witness/extension line) của một trục khác. Nếu ưu tiên bắt nét gần trước, con số sẽ bị gán nhầm trục (ví dụ kích thước trục Bắc bị gán nhầm sang trục Đông), gây vỡ toàn bộ chuỗi khép kín không gian.
4. **Đường cong Bezier CAD (Arcs & Circles)**: PdfPig trả về `PdfSubpath.BezierCurve` cho các cung tròn, vòng tròn co uốn và đám mây sửa đổi (revision cloud). Bỏ qua các lệnh này làm mất các ký hiệu phụ kiện uốn cong và biên dạng bao quanh.
5. **Yêu cầu phi hardcode**: Giải pháp phải hoàn toàn tự động hóa từ khâu phát hiện bản vẽ SHX, gọi bộ trích xuất OCR, tính góc xoay, giải kích thước và khép kín toạ độ 3D, tuyệt đối không chèn mã cứng theo tên tệp hay giá trị toạ độ cụ thể.

## Quyết định (Decision)
1. **Cơ chế Tự động Kích hoạt OCR Độc lập (`tools/pdf_ocr.py` & `IsoPdfReader`)**:
   - `ShouldAutoOcr`: Tự động nhận diện bản vẽ AutoCAD SHX khi số lượng text font $< 50$ và tổng số entity $> 500$.
   - Tự động gọi script `tools/pdf_ocr.py` sử dụng `pypdfium2` (render tỷ lệ 3x) kết hợp `rapidocr_onnxruntime` để xuất tệp `.ocr.json` tự động ngay khi đọc PDF.
   - Tính toán góc nghiêng chính xác `RotationDeg` từ véc-tơ đáy $(p_0, p_1)$ trong không gian toạ độ PDF:
     $$\theta = \left(\text{atan2}(\Delta y, \Delta x) \cdot \frac{180}{\pi} + 360\right) \pmod{360}$$
   - Nhận diện chữ đứng (trục Up $90^\circ$) khi tỷ lệ khung chữ $h > 1.25 w$.
2. **Ưu tiên Đường dóng Chỉ thị (Leader-First Resolution)**:
   - Trong `IsoGraph.AssignDimensions`: Với các con số kích thước có hướng chữ không nằm trên trục chuẩn, thuật toán luôn kiểm tra và truy vết theo đường dóng chỉ thị (`by = "leader"`) trước để xác định chính xác đường dóng kích thước (`dline`) và trục chuẩn.
   - Chỉ khi không có đường dóng (`leader`) mới xét đến nét mảnh dóng kích thước đồng trục lân cận ($\le 16\text{ pt}$). Điều này ngăn chặn triệt để hiện tượng vạch phân cách hoặc nhãn thiết bị (như van `KV-0509`) làm sai lệch kích thước trục.
3. **Bảo toàn Đường cong Bezier CAD**:
   - Trong `IsoPdfReader`: Bổ sung xử lý `PdfSubpath.BezierCurve` bằng cách tạo đường nối từ điểm hiện tại đến `b.EndPoint`, giữ nguyên hình học co uốn và đám mây sửa đổi.
4. **Cơ chế Khớp Lân cận Dự phòng (Proximity Fallback)**:
   - Trong `IsoGraph.AssignDimensions`: Khi một kích thước không thể khớp trực tiếp vào một chuỗi liên tục qua `MapToChain`, hệ thống tự động fallback sang phân đoạn ứng viên gần nhất theo trục không gian chuẩn trong phạm vi `DimReach`, ngăn chặn việc kích thước bị rơi vào `UnassignedDimensions`.
5. **Nhận diện Vùng Bao Linh hoạt (Flexible Box Detection)**:
   - Mở rộng điều kiện trong `IsBoxed` để nhận diện các hình bao đóng gồm ít nhất 3 cạnh hoặc vòng cung khép kín (như tam giác sửa đổi $\Delta \text{B}$ hoặc đám mây sửa đổi), ngăn chặn các số hiệu sửa đổi (Revision mark) bị gán nhầm làm chiều dài ống.

## Hệ quả (Consequences)
- **Ưu điểm**:
   - Bản vẽ AutoCAD SHX phức tạp như `LIN-150A-1123-01.pdf` được đọc và dựng hoàn toàn tự động 100%:
     - Nhận diện đủ 12 đoạn ống chính, 5 co, 3 tê, tổng chiều dài $30.2\text{ m}$.
     - Toạ độ 3D các nhánh khớp chính xác từng milimet với thiết kế bản vẽ:
       - Header chính: $E=15708, N=25671 \to 12533, EL=+11018$.
       - Nhánh 1: $E=13623, N=24220, EL=+1191$.
       - Nhánh 2: $E=13623, N=21520, EL=+1191$.
   - Bản vẽ đường ống công nghệ chuẩn `335-PA-286.pdf` duy trì độ chính xác khép kín hoàn hảo ($< 5\text{ mm}$), không có bất kỳ xung đột nào.
   - Toàn bộ bộ kiểm thử: **350/350 tests Green** (Architecture: 6, Agent: 61, Core: 224, Iso: 31, Dxf: 28).
- **Hạn chế**:
   - Để kích hoạt OCR tự động cho các bản vẽ phông SHX trên môi trường mới, máy tính cần cài sẵn Python với các thư viện `pypdfium2` và `rapidocr-onnxruntime`.
