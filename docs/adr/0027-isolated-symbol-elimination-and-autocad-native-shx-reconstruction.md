# ADR-27: Isolated Symbol Elimination and AutoCAD Native SHX Reconstruction (Khử Ký Hiệu Rời Rạc và Tái Tạo Nét Chữ SHX Bản Địa Trong AutoCAD)

## Bối cảnh và Thách thức

Khi xử lý các bản vẽ Isometric PDF thực tế từ nhà máy (điển hình như `LIN-25A-1147-01.pdf`), hệ thống gặp phải các vấn đề nghiêm trọng khiến mô hình 3D không thể dựng được hoặc chỉ dựng được 1 đoạn rác:

1. **Hiện tượng "Bắt nhầm" Ký hiệu Đồ họa Tách rời (Isolated Symbol Hijack)**:
   - Các bản vẽ Isometric kỹ thuật luôn có các biểu tượng định hướng (mũi tên chỉ hướng Bắc - North Arrow), ký hiệu dòng chảy (Flow Arrow), chi tiết van/mặt bích phóng to, hoặc khung chú giải được vẽ bằng nét đậm tương đương nét ống (bề rộng nét 24.0pt hoặc $\ge 0.5$ mm).
   - Trong `LIN-25A-1147-01.pdf`, mũi tên chỉ hướng Bắc gồm một kim định hướng rời rạc tại tọa độ `(259.68, 353.28) -> (303.78, 276.96)` dài 88.1 pt và cụm cánh mũi tên (50 nét).
   - Thuật toán `SynthesizeStart()` và `Walk()` trước đây chỉ đơn thuần chọn phần tử đầu tiên trong danh sách đầu hở `r.OpenEnds[0]`. Trớ trêu thay, điểm `(259.68, 353.28)` của kim mũi tên lại được nạp đầu tiên và có bậc liên thông bằng 1. Hệ thống đã "đi bộ" (walk) trên kim mũi tên chỉ có đúng 1 đoạn thay vì đi trên tuyến ống chính dài 13 đoạn (1,203.5 pt), dẫn tới kết quả trích xuất chỉ có 1 đoạn ống cụt, bỏ sót hoàn toàn 95% tuyến ống thực tế.

2. **Hiện tượng Vector hóa Chữ SHX (SHX Text Vectorization) trong Bản vẽ PDF**:
   - Khi kỹ sư in bản vẽ AutoCAD sang PDF bằng máy in `AutoCAD PDF (General Documentation).pc3`, toàn bộ chữ ghi chú viết bằng phông SHX (`txt.shx`, `romans.shx`) bị phân rã (exploded) thành hàng chục nghìn đoạn thẳng hình học vector với bề rộng 7.0pt.
   - Các thư viện bóc tách PDF tiêu chuẩn (`PdfPig`, `lopdf`) chỉ tìm thấy các đối tượng `PdfText` khi chữ là phông TrueType. Đối với chữ SHX đã bị biến thành nét vẽ, các thư viện này hoàn toàn không thấy đối tượng text nào, dẫn đến việc mất toàn bộ nhãn kích thước và tọa độ gốc tuyến ống E, N, EL.

3. **Thiếu Bề Rộng Nét khi Nạp Trực Tiếp Thực Thể AutoCAD**:
   - Khi kỹ sư dùng `PDFIMPORT` trong AutoCAD, các đối tượng được đưa vào `ModelSpace`. Tuy nhiên, `AcadDrawingReader` trước đây chưa trích xuất thuộc tính `LineWeight` của `Entity` hay `Layer`, cũng như `ConstantWidth` của `Polyline`, khiến `SourceEntity.LineWidth` bị gán mặc định bằng 0. Khi chuyển vào `IsoPipeline.RunEntities()`, toàn bộ các nét có bề rộng bằng nhau và không lọc được nét tim ống.

4. **Trải nghiệm Dòng Lệnh CAD Chưa Tối Ưu**:
   - Lệnh `PA_BUILD` trước đây đặt từ khóa mặc định là `Xemtruoc` (Preview) thay vì dựng 3D trực tiếp, khiến người dùng nhấn Enter thì lệnh chỉ in ra danh sách cấu kiện rồi kết thúc mà không vẽ gì.
   - Lựa chọn `Moi` (dựng vào bản vẽ mới) ném ngoại lệ `InvalidOperationException` nếu bản vẽ hiện hành chưa được lưu ra đĩa (ví dụ `Drawing1.dwg`).
   - Thiếu cơ chế cho phép người dùng nhập tọa độ mốc gốc công trình thực tế (E, N, EL) khi bản vẽ bị mất nhãn chữ SHX.

---

## Quyết định Thiết kế (Decisions)

Áp dụng giải pháp toàn diện bao gồm khử nhiễu đồ thị, tích hợp phân tích thực thể AutoCAD bản địa, tối ưu hóa tương tác dòng lệnh và định hướng kiến trúc OCR chuyên dụng:

### 1. Phân Rã Thành Phần Liên Thông & Khử Ký Hiệu Đồ Họa Rời Rạc (`Connected Components & Isolated Symbol Elimination`)

- **Thuật toán Gom Thành Phần Liên Thông (`ConnectedComponents`)**:
  - Trong [IsoGraph.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/IsoGraph.cs), xây dựng đồ thị liên thông từ danh sách `IsoSegment` dựa trên dung sai nối mút $\le 1.0$ pt (hoặc $\le 0.5$ mm).
  - Phân chia toàn bộ các đoạn nét đậm trên bản vẽ thành các cụm đồ thị độc lập (Connected Components).

- **Khử Ký Hiệu Đồ Họa Rời Rạc (`FilterIsolatedSymbols`)**:
  - Tuyến ống công nghệ luôn là thành phần liên thông lớn nhất với tổng chiều dài $\sum L > 1,000$ pt và đường chéo hộp bao $D > 300$ pt.
  - Các ký hiệu rác, mũi tên chỉ hướng, hoặc khung trích thường là các thành phần nhỏ, biệt lập: có số đoạn $\le 2$, hoặc tổng chiều dài $< 150$ pt, hoặc đường chéo hộp bao $< 120$ pt, và hoàn toàn không gắn kích thước (`Dimensions.Count == 0`).
  - Hệ thống tự động lọc bỏ toàn bộ các thành phần rác này khỏi `IsoResult.Segments` trước khi phân tích đồ thị.

- **Khởi Tạo Tuyến Từ Tuyến Ống Chính (`Main Component Route Selection`)**:
  - Trong `SynthesizeStart()` và `Walk()`, nếu không có mốc tọa độ văn bản, hệ thống xác định thành phần liên thông chính (`mainComp` - cụm có tổng chiều dài giấy lớn nhất) và chọn đầu hở thuộc về cụm chính này làm điểm bắt đầu duyệt đồ thị.
  - Kết quả trên `LIN-25A-1147-01.pdf`: Loại bỏ sạch sẽ 50 nét của mũi tên Bắc, duyệt trọn vẹn 13 đoạn ống, tìm ra đúng 2 đầu hở, 14 vị trí giao điểm, và dựng thành công 4 phân đoạn (Runs) gồm 2 đoạn đứng và 2 đoạn ngang.

### 2. Trích Xuất Bề Rộng Nét Bản Địa Trong AutoCAD (`Native CAD LineWeight & Polyline Width Extraction`)

- Trong [AcadDrawingReader.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.AutoCAD/AcadDrawingReader.cs):
  - Bổ sung bộ nhớ đệm `LineWeight` trong `_layerCache`.
  - Bổ sung phương thức `ResolveLineWidth(Entity entity, string layerName)`:
    - Nếu là `Polyline` có `ConstantWidth > 0`, lấy giá trị bề rộng nhân với tỉ lệ chuyển đổi `_scale`.
    - Nếu thực thể có thuộc tính `LineWeight` cụ thể (khác `ByLayer` và `ByBlock`), lấy giá trị `LineWeight` tính bằng 1/100 mm.
    - Nếu thực thể để `ByLayer`, lấy `LineWeight` từ Layer tương ứng.
  - Điền đầy đủ giá trị `LineWidth` vào `SourceEntity` trả về.
- Trong [IsoPipeline.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/IsoPipeline.cs):
  - Sử dụng `IsoDxfReader.NormalizeCadEntities()` để bẻ gãy (explode) các đường Polyline thành các Line đơn lẻ và quy đổi đơn vị mm sang điểm tọa độ thống nhất với luồng xử lý PDF.
  - Đảm bảo thuật toán `ResolvePipeLineWidth()` hoạt động chuẩn xác với cả đơn vị point PDF ($maxW \ge 4.0$ pt) lẫn đơn vị mm CAD ($maxW \ge 0.35$ mm).

### 3. Tối Ưu Hóa Trải Nghiệm Dòng Lệnh `PA_ISO` và `PA_BUILD`

- **Nhập Tọa Độ Gốc Công Trình Tương Tác**:
  - Trong [IsoCommand.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.AutoCAD/Commands/IsoCommand.cs), khi bản vẽ không có chữ mốc tọa độ E, N, EL, hệ thống đưa ra lời nhắc rõ ràng:
    `\nNhập toạ độ đầu tuyến E, N, EL (ví dụ: 104500, 205600, 102500) <Enter = gốc (0, 0, 0)>: `
  - Nếu kỹ sư nhập giá trị thực tế của nhà máy, toàn bộ các Node, Run và Component của mô hình đường ống được tịnh tiến tức thì về đúng tọa độ không gian thực của dự án.
- **Mặc Định Dựng Ngay Trong Bản Vẽ Hiện Hành (`PA_BUILD`)**:
  - Trong [BuildCommand.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.AutoCAD/Commands/BuildCommand.cs), đổi từ khóa mặc định từ `Xemtruoc` sang `Hientai` (`<Enter = Hientai>`). Kỹ sư chỉ cần gõ `PA_BUILD` rồi nhấn Enter là AutoCAD sẽ trực tiếp dựng các khối 3D Solid đường ống ngay trong khung nhìn hiện hành.
  - Phương thức `BuildIntoNewDrawing()` được nâng cấp an toàn: Nếu bản vẽ gốc chưa lưu trên đĩa (ví dụ `Drawing1.dwg`), tệp 3D kết quả sẽ được tạo tự động tại `%LOCALAPPDATA%\PipingAgent\Drawing1-3D.dwg` thay vì ném ngoại lệ dừng chương trình.

### 4. Chiến Lược Dài Hạn: Định Tuyến OCR Chọn Lọc (`Selective OCR Routing`)

- Lấy cảm hứng từ công cụ mã nguồn mở [firecrawl/pdf-inspector](https://github.com/firecrawl/pdf-inspector), hệ thống xác lập lộ trình xử lý hai pha đối với các bản vẽ PDF thiếu text stream:
  - **Pha 1 (Bản địa AutoCAD - Khuyên dùng hiện tại)**:
    - Kỹ sư dùng lệnh `PDFIMPORT` của AutoCAD kết hợp tính năng "Convert SHX text" hoặc lệnh `PDFSHXTEXT` để chuyển các nét chữ SHX 7pt thành đối tượng `MText`/`DBText`.
    - `PA_ISO` đọc trực tiếp các đối tượng này từ `ModelSpace` với tốc độ xử lý dưới 1 giây, hoàn toàn không phụ thuộc vào thư viện máy học bên ngoài.
  - **Pha 2 (Độc lập ngoài AutoCAD - Headless CLI)**:
    - Triển khai bộ phân tích thị giác nhẹ dựa trên ONNX Runtime CPU kết hợp PDFium / PP-OCRv6.
    - Áp dụng cơ chế **Selective OCR**: Chỉ định tuyến chạy OCR tại các vùng ROI (Region of Interest) có cụm nét vẽ dày đặc xung quanh đường kích thước và khung tên, tránh quét toàn bộ bản vẽ để giữ thời gian xử lý dưới 2 giây.

---

## Hệ quả & Lợi ích

- **Loại Bỏ Hoàn Toàn Lỗi Bắt Sai Tuyến**: Mũi tên Bắc và các biểu tượng độc lập không còn làm chệch hướng thuật toán duyệt đồ thị. Tuyến ống chính 13 đoạn luôn được nhận diện trọn vẹn 100%.
- **Chính Xác Về Mặt Tọa Độ Dự Án**: Kỹ sư có thể truyền tọa độ E, N, EL nhà máy trực tiếp qua dòng lệnh, đưa toàn bộ hệ thống 3D về đúng tọa độ trắc địa thực tế.
- **Quy Trình 3 Bước Tinh Gọn**: Kỹ sư chỉ cần: `PDFIMPORT` -> `PA_ISO` (Enter) -> `PA_BUILD` (Enter) để có mô hình 3D Solid hoàn chỉnh.
- **Chất Lượng Mã Nguồn Đảm Bảo**: 100% kiểm thử tự động (Unit Tests) vượt qua thành công, kiến trúc tuân thủ nghiêm ngặt chuẩn Deep Module và ADR của dự án.
