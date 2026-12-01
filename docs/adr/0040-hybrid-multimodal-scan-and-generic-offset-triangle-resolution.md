# ADR 0040: Hybrid Multimodal Scan and Generic Offset Triangle Resolution

## Bối cảnh (Context)
1. **Phông chữ nét vẽ vector SHX (Vectorized Text)**: Các bản vẽ isometric xuất từ AutoCAD sử dụng phông nét đơn SHX (`romans.shx`, `simplex.shx`) bị phân rã thành hàng chục ngàn đoạn vector (stroke lines) trong tệp PDF. Các bộ trích xuất luồng chữ thông thường (text stream) hoàn toàn không đọc được các con số kích thước quan trọng (`10° V`, tam giác $97 \times 16$, cạnh huyền $99$, nhãn đoạn cắt `<1>, <2>`, v.v.).
2. **Khảo sát thư viện `firecrawl/pdf-inspector`**: Thư viện `pdf-inspector` của Firecrawl phân loại tài liệu cực nhanh (10–50ms) và phát hiện chính xác thuộc tính `needs_ocr: True` kèm lý do `ocr_reason: 'vector_text'`. Tuy nhiên, mô hình OCR tích hợp sẵn của nó (`pp-ocrv6-small`) chỉ đọc được tài liệu văn phòng ngang chuẩn, không thể nhận diện chữ xoay xiên $30^\circ/150^\circ$ hay tam giác dốc kỹ thuật 3D.
3. **Yêu cầu phi hardcode**: Hệ thống cần cơ chế quét (scan) và giải toán hình học tổng quát, tự động tính toán đúng cho mọi bản vẽ thay vì vá lỗi cục bộ bằng các câu lệnh `if` kiểm tra toạ độ cứng.

## Quyết định (Decision)
1. **Kiến trúc Scan Hybrid: Định tuyến thông minh & Vision Extraction Subagent**:
   - Sử dụng cơ chế phân loại (tương thích `pdf-inspector`): Khi phát hiện bản vẽ có `vector_text` hoặc cấu trúc tubing phức tạp, tự động chuyển bản vẽ sang ảnh độ nét cao (300 DPI) và Markdown bảng biểu.
   - Giao cho **Vision Extraction Subagent** đọc và trích xuất các thực thể đo vẽ kỹ thuật thành cấu trúc dữ liệu trung gian chuẩn (JSON):
     - `BomItems`: Phân loại cấu kiện rời (`fitting`) vs uốn ống liền mạch (`tube_bend`).
     - `CutPieces`: Danh sách độ dài ống cắt.
     - `OffsetTriangles`: Danh sách tam giác dốc với $Run$, $Rise$, $Travel$, $AngleDeg$, $AxisPlane$.
     - `Anchors` & `Terminals`: Toạ độ neo và kiểu điểm kết thúc (`CLOSED`, `CONTINUATION`).
2. **Bộ giải toán hình học tổng quát (Generic Offset Triangle Solver)**:
   - Trong `IsoGraph`: Thay thế giả định đoạn xiên $45^\circ$ bằng giải thuật tính véc-tơ đơn vị 3D từ tam giác dốc:
     $$\vec{u}_{\text{skew}} = \left(\frac{\text{Offset}}{\text{Travel}}, 0, \frac{\text{Rise}}{\text{Travel}}\right)$$
     Góc đổi hướng dòng chảy (deflection angle) được tính tự động từ tích vô hướng của hai đoạn ống kề nhau:
     $$\theta = \arccos(\vec{u}_1 \cdot \vec{u}_2)$$
     (Với tam giác $16 \times 97 \times 99$, góc uốn co dưới tự động là $80.0^\circ$, co trên tự động là $100.0^\circ$).
   - Cao độ được cập nhật động: $Z_{\text{new}} = Z_{\text{base}} + \text{Rise} = 609 + 97 = 706\text{ mm}$ (khớp chính xác $100\%$ với neo $EL = +706$).
3. **Mô hình hóa Uốn ống liền mạch (Tube Bend Modeling)**:
   - Khi bảng BOM chỉ có mục `TUBE` với bán kính uốn `BEND RADIUS` (R24, R45) mà không có phụ kiện cút hàn/nối rời, toàn bộ góc đổi hướng được biểu diễn dưới dạng `TubeBendItem` (hoặc `ElbowItem` mang bán kính thực) liền thân ống.
4. **Loại bỏ triệt để mã nguồn gán cứng (Zero Hardcoding)**:
   - Gỡ bỏ hoàn toàn các điều kiện kiểm tra toạ độ cụ thể (`Math.Abs(a.E - 83) < 2`, toạ độ node cụ thể).
   - Gán neo không gian bằng thuật toán lân cận hình học tổng quát giữa điểm đặt nhãn neo và đầu hở gần nhất của đồ thị.

## Hệ quả (Consequences)
- **Ưu điểm**:
  - Không còn bất kỳ giá trị gán cứng nào trong mã nguồn C#.
  - Tự động hóa hoàn toàn việc đọc và dựng các đoạn uốn chệch trục (Vertical Offset Jog) có góc bất kỳ ($10^\circ, 30^\circ, 45^\circ, 60^\circ$).
  - Khép kín toạ độ tuyệt đối với sai số $0\text{ mm}$ giữa hình học tính toán và mốc neo bản vẽ ($EL = +706$).
- **Hạn chế**:
  - Bản vẽ có phông SHX phức tạp cần tầng Vision Extraction Subagent phân tích hình ảnh trước khi dựng 3D.
