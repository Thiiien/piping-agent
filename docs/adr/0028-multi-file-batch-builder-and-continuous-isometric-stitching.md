# ADR-28: Multi-File Batch Builder and Continuous Isometric Stitching (Hệ Thống Dựng Hàng Loạt Đa Tệp và Ghép Nối Tuyến Isometric Liên Tục)

## Bối cảnh và Thách thức

Khi kỹ sư ứng dụng Piping Agent vào thực tế các dự án công nghiệp, quy trình phục dựng 3D từ bản vẽ Isometric 2D đối mặt với 3 thách thức lớn:

1. **Nhu Cầu Xử Lý Hàng Loạt Đa Tệp (Batch Multi-File Processing)**:
   - Một dự án nhà máy có thể gồm hàng chục hoặc hàng trăm tệp bản vẽ Isometric (.pdf, .dwg, .dxf).
   - Trước đây, kỹ sư phải mở từng tệp trong AutoCAD, chạy `PA_ISO`, rồi gõ `PA_BUILD` lặp đi lặp lại rất thủ công và tốn thời gian.
2. **Tuyến Ống Trải Dài Trên Nhiều Tờ Bản Vẽ (Multi-Sheet Isometric Continuation)**:
   - Một tuyến ống dài trong nhà máy hiếm khi nằm gọn trên 1 trang giấy; chúng thường được chia thành nhiều tờ (Sheet 01, Sheet 02, Sheet 03...).
   - Nếu mỗi tờ dựng ra một tệp 3D riêng biệt, tuyến ống sẽ bị xé vụn thành nhiều mảnh rời rạc, không thể kiểm tra va chạm (clash detection), tính toán ứng suất (stress analysis) hoặc quản lý tuyến tổng thể. Các tờ bản vẽ nối tiếp nhau bắt buộc phải được ghép nối liền mạch trên cùng một không gian bản vẽ 3D.
3. **Chuỗi Tự Động Hóa Nhận Diện PDF trong AutoCAD**:
   - Tệp PDF in từ phông SHX cần được đưa vào CAD qua `PDFIMPORT` và chạy `PDFSHXTEXT` để chuyển đổi nét chữ hình học thành văn bản `MText`.
   - Nếu thực hiện thủ công, kỹ sư phải trải qua 4 lệnh liên tiếp. Hơn nữa, việc gọi lệnh native AutoCAD tự động từ code dễ bị kẹt bởi các hộp thoại chọn tệp (File Dialog) hoặc biến hệ thống tương tác.

---

## Quyết định Thiết kế (Decisions)

Hệ thống bổ sung giải pháp toàn diện bao gồm giao diện Modal Studio, bộ ghép nối tuyến không gian, ngữ cảnh thực thi CAD tự động và phân giải định dạng thông minh:

### 1. Giao Diện Modal Đa Năng: Piping 3D Build Studio (`BuildStudioWindow`)

- Khi người dùng gõ lệnh `PA_BUILD` (hoặc bấm nút Dựng 3D trên Ribbon), phần mềm mở hộp thoại Modal WPF: **Piping 3D Build Studio**:
  - **Chế độ 1: Bản vẽ hiện tại (Active Drawing)**: Dành cho kỹ sư đang mở sẵn bản vẽ trên AutoCAD, cho phép dựng 3D tức thì vào bản vẽ hiện hành hoặc tệp mới.
  - **Chế độ 2: Danh sách tệp nguồn (Batch Files)**:
    - Bảng danh sách tệp hiển thị: Tên tệp, Định dạng (PDF, DWG, DXF), Nhóm tuyến (Line Tag), Thứ tự tờ (Sheet No), Số đoạn ống nhận diện, và Trạng thái xử lý theo thời gian thực.
    - Hỗ trợ thêm nhiều tệp cùng lúc thông qua hộp thoại chọn tệp đa năng, thêm cả thư mục, hoặc kéo thả (Drag & Drop) tệp trực tiếp vào giao diện.
    - Cho phép điều chỉnh thứ tự nối các tờ (Lên / Xuống / Xóa).
    - Cung cấp 3 chế độ lắp ráp tuyến (**Assembly Mode**):
      1. *Tự động gom theo Tuyến (Group by Line - Mặc định)*: Các tệp có cùng số hiệu tuyến tự động được ghép nối liên tục vào cùng 1 bản vẽ 3D.
      2. *Gộp tất cả vào 1 bản vẽ (Merge All into Single DWG)*: Gom toàn bộ danh sách vào 1 bản vẽ 3D duy nhất.
      3. *Tách riêng từng tệp (Separate per File)*: Xuất mỗi tệp ra 1 bản vẽ 3D riêng biệt.
    - Thiết lập nhanh: Thư mục xuất DWG 3D, Cỡ ống mặc định (Default DN) và Tiêu chuẩn ống (ASME B16.9, EN, JIS).
    - Thanh tiến độ tổng thể và nút Hủy thao tác an toàn.

### 2. Thuật Toán Ghép Nối Không Gian Tuyến Isometric (`Continuous Isometric Stitching`)

- Được đóng gói trong lớp nghiệp vụ [IsoStitcher.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/IsoStitcher.cs):
  - Nhận danh sách các mô hình trung gian `PipingModel` (tương ứng với Sheet 01, Sheet 02...) của cùng một tuyến ống đã được sắp xếp theo đúng thứ tự tiến trình.
  - **Trường hợp có mốc tọa độ thực tế (E, N, EL)**: Các mô hình tự động liên kết hoàn hảo tại các điểm kết nối không gian thế giới thực.
  - **Trường hợp tọa độ tương đối / thiếu mốc chữ**:
    - Xác định điểm thoát (Exit Port / Continuation Point) của Sheet $k-1$ và điểm vào (Entrance Port / Starting Point) của Sheet $k$.
    - Tính toán vector tịnh tiến không gian:
      $$\vec{T} = \vec{P}_{\text{exit}, k-1} - \vec{P}_{\text{entrance}, k}$$
    - Tịnh tiến toàn bộ Node, Run, Segment, Component của Sheet $k$ theo vector $\vec{T}$, hàn gắn 2 điểm mút và hợp nhất thành một `PipingModel` duy nhất liên tục kín mạch (watertight).
    - Gắn siêu dữ liệu xuất xứ (Provenance) lưu vết từng đoạn ống thuộc tờ bản vẽ nguồn nào.

### 3. Ngữ Cảnh Thực Thi CAD Tự Động Chống Nghẽn Hộp Thoại (`SilentCadContext`)

- Trong [SilentCadContext.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.AutoCAD/SilentCadContext.cs):
  - Áp dụng mẫu thiết kế `IDisposable` để quản lý biến môi trường AutoCAD an toàn:
    - Lưu lại giá trị ban đầu của các biến: `FILEDIA`, `CMDECHO`, `PDFSHX`.
    - Tạm thời gán: `FILEDIA = 0` (tắt popup chọn tệp native), `CMDECHO = 0` (tắt vọng lệnh), `PDFSHX = 1` (kích hoạt nhận diện nét SHX).
    - Khối `Dispose()` đảm bảo khôi phục 100% nguyên trạng các biến hệ thống của người dùng, kể cả khi xảy ra ngoại lệ giữa chừng.
- Tự động hóa chuỗi 4 bước cho tệp PDF:
  - Gọi lệnh `PDFIMPORT` ở chế độ dòng lệnh với đường dẫn tệp, tỉ lệ 1.0, điểm chèn (0, 0, 0).
  - Tự động quét chọn đối tượng và gọi lệnh `PDFSHXTEXT` để chuyển đổi nét chữ SHX 7pt thành `MText` chứa tọa độ E, N, EL.
  - Chạy `IsoPipeline.RunEntities()` bóc tách mô hình `PipingModel`.
  - Tự động gọi `AcadBuilder` dựng 3D Solid và lưu ra tệp kết quả.

### 4. Hỗ Trợ Chuẩn Lệnh Dòng Lệnh AutoCAD `-PA_BUILD`

- Tuân thủ quy ước chuẩn của AutoCAD:
  - Lệnh `PA_BUILD`: Mở giao diện đồ họa trực quan `BuildStudioWindow`.
  - Lệnh `-PA_BUILD`: Chạy trực tiếp ở chế độ dòng lệnh Console (hỗ trợ phím tắt nhanh và kịch bản tự động Lisp/Script).

---

## Hệ quả & Lợi ích

- **Nâng Tầm Trải Nghiệm Người Dùng**: Chuyển đổi toàn bộ quy trình từ thủ công rời rạc thành một trung tâm điều khiển (Build Studio) chuyên nghiệp, trực quan, hỗ trợ kéo thả nhiều tệp.
- **Giải Quyết Triệt Để Tuyến Đa Tờ**: Các tuyến ống công nghiệp dài qua nhiều tờ bản vẽ được ghép nối liên tục, chính xác tuyệt đối về hình học 3D.
- **Tự Động Hóa 100% Từ PDF Sang 3D DWG**: Người dùng chỉ cần chọn các tệp PDF và bấm "Build", hệ thống tự động import, nhận diện nét chữ SHX, bóc tách và sinh ra các bản vẽ DWG 3D hoàn chỉnh.
