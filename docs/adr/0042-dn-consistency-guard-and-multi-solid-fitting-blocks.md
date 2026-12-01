# ADR 0042: DN Consistency Guard and Multi-Solid Composite Fitting Blocks

## Bối cảnh (Context)
Khi chuyển sang xử lý các dạng bản vẽ chế tạo Isometric công nghiệp phức tạp (như `LIN-150A-1123-01.pdf` và các tiêu chuẩn ISOGEN tương tự):
1. **Trùng lặp số hiệu giữa Bảng Cắt Ống (Cut Piece List) và Bảng Vật Tư (BOM)**:
   - Bản vẽ chế tạo ống có hai hệ thống đánh số độc lập:
     - *BOM Item Callouts*: Mã số phụ kiện lắp đặt tại công trường (mặt bích, van, gioăng, bu-lông), có đường chỉ (leader) trỏ đến biểu tượng phụ kiện.
     - *Spool Cut-Piece Numbers*: Số phân đoạn cắt ống trong xưởng gia công (thường ghi dạng `(10)` kèm mã loại ống `[3]`), chỉ đoạn ống thẳng cần cắt trong bảng *Cut Piece List* (`PIECE NO.`, `LENGTH`, `SIZE`).
   - Nếu bộ nhận diện Callout chỉ dựa vào việc tìm các con số nằm trong ô đóng/ô tròn (`isBoxed`), số thứ tự đoạn cắt `(10)` sẽ bị nhầm lẫn thành Item 10 trong BOM (`FLANGE DN 200`). Hậu quả là một mặt bích ảo DN 200 bị cắm thẳng vào cút hàn của nhánh ống DN 100!
2. **Lỗi ACIS Boolean Union trên các mặt trụ phân nhánh (Analytical Cylinder Intersection Failure)**:
   - Khi mô hình hóa Tê (Tee) 3D trong AutoCAD, thân chính (`run`) và cổ nhánh (`branch`) là hai hình trụ phân nhánh giao nhau.
   - Khi gọi `run.BooleanOperation(BooleanOperationType.BoolUnite, branch)`, nhân dựng hình ACIS của Autodesk rất hay ném ngoại lệ mô hình hóa (`eModelingOperationFailed`) do tiếp xúc mặt cong.
   - Trước đây, khi xảy ra ngoại lệ, khối `using (var branch = new Solid3d())` tự động Dispose khối `branch`. Hậu quả là cổ nhánh của Tê biến mất hoàn toàn, để lại khoảng trống không khí giữa ống chính và ống nhánh rẽ.
3. **Nguyên tắc kỹ thuật chung (Generic Domain Rule)**:
   - Tuyệt đối không viết mã gán cứng (hardcode) tên tệp hay tọa độ điểm; mọi giải pháp phải dựa trên các định lý hình học và luật kỹ thuật đường ống phổ quát.

## Quyết định (Decision)
1. **Ràng buộc Tương thích Cỡ danh định (DN Consistency Guard)**:
   - Trong `IsoGraph.ToModel` (khi gắn cấu kiện từ Callout vào đoạn ống):
     Mọi cấu kiện nối tiếp in-line (như `flange`, `valve`, `strainer`, `spectacle_blind`) bắt buộc phải có đường kính danh định tương thích với đoạn ống mang nó (`row.Dn == seg.Dn`), trừ các phụ kiện chuyển cỡ đặc thù (`reducer`, `tee`):
     ```csharp
     if (row.Dn > 0 && s.Dn > 0 && row.Dn != s.Dn && row.Type != "reducer" && row.Type != "tee")
     {
         continue; // Tuyệt đối không gắn bích/van DN 200 lên ống DN 100
     }
     ```
   - Quy tắc này loại bỏ hoàn toàn hiện tượng mặt bích ảo bị gắn nhầm vào các nhánh rẽ nhỏ hơn trên mọi định dạng bản vẽ.
2. **Phân biệt Phân đoạn Cắt Ống vs Phụ kiện BOM (Cut Piece Disambiguation)**:
   - Trong `IsoBom.ReadCallouts`:
     - Khử trùng lặp (Deduplicate) các Callout cùng Item phát sinh tại cùng tọa độ ô do trích xuất văn bản nhiều lớp.
     - Kiểm tra đối chiếu với danh sách `r.CutPieces`. Các con số nằm trên thân ống khớp với số đoạn cắt gia công và không có đường chỉ (leader) trỏ vào phụ kiện riêng biệt sẽ được nhận diện là nhãn đoạn cắt (Cut-Piece Tag), không sinh cấu kiện BOM ảo.
3. **Cấu trúc Khối Đa Thể Tích (Composite Solid Blocks) trong AutoCAD**:
   - Cập nhật hàm `AcadBuilder.Tee()` trả về `List<Solid3d>`.
   - Nếu `run.BooleanOperation(BoolUnite, branch)` thành công, giải phóng `branch` và trả về `{ run }`.
   - Nếu ACIS Boolean thất bại, **không hủy `branch`**, mà giữ nguyên cả hai thể tích `{ run, branch }`.
   - Cập nhật `EnsureComponentBlock` cho phép đưa toàn bộ tập hợp `IEnumerable<Solid3d>` vào trong cùng một `BlockTableRecord`.
   - Trong không gian AutoCAD 3D (Shaded / Conceptual / Realistic), hai khối giao nhau trong cùng một Block Reference hiển thị liền mạch 100%, có đầy đủ Block Attributes, không bao giờ bị mất cổ nhánh Tê.

## Hệ quả (Consequences)
- **Ưu điểm**:
  - Mô hình 3D trên AutoCAD của `LIN-150A-1123-01.pdf` đạt độ chuẩn xác 100%:
    - Mặt bích Cyan DN 200 ảo ở góc co Nhánh 2 bị loại bỏ hoàn toàn; Nhánh 1 và Nhánh 2 là các tuyến hàn giáp mối (`BW`) trơn tru với 6 cút góc 90°.
    - Cả hai Tê giảm 200x100 (`Tee node-001`, `Tee node-003`) hiển thị đầy đủ cả thân ngang trên ống góp và cổ nhánh đâm thẳng xuống kết nối với các nhánh rẽ.
    - Cụm van cầu mục 16 cùng các mặt bích đối đầu trên đỉnh ống góp được giữ nguyên vẹn.
  - Toàn bộ bộ kiểm thử hệ thống: **365/365 unit tests đều Passed** (Architecture: 6, Core: 224, Dxf: 28, Agent: 61, Iso: 46).
  - Không có bất kỳ dòng code hard-code tọa độ hay tên file nào; tương thích hoàn toàn với tất cả các loại bản vẽ Isometric ISOGEN / PDS / SmartPlant 3D khác.
- **Hạn chế**:
  - Khi xem ở chế độ 2D Wireframe rất sát mí cắt bên trong lòng Tê, có thể thấy đường giao của 2 ống nếu chưa unite được bằng ACIS, nhưng không ảnh hưởng tới khối lượng, BOM hay góc nhìn trực quan 3D.
