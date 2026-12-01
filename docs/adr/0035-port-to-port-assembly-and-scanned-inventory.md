# ADR-0035: Port-to-Port Assembly Architecture, Editable Component Inventory in Modal, and Drawing-Tagged Blocks (Kiến trúc Lắp ráp Cổng nối Cổng, Bảng Kiểm kê Cấu kiện Chỉnh sửa được trên Modal và Đóng gói Khối mang Mã Bản vẽ)

## Bối cảnh và Thách thức (Context & Problem Statement)

Khi kiểm tra quá trình dựng mô hình 3D trong AutoCAD cho các bản vẽ đường ống và ống đo đạc vi sinh (như `0.5"-T-AIR-001-S3H3-N`):
1. **Lỗi hở tuyến ống vật lý do cơ chế cắt tỉa rời rạc (Pipeline Disconnection & Gap Bug)**:
   - Cơ chế dựng hình cũ áp dụng phương pháp cắt tỉa đoạn ống (*segment trimming*) tại các Node giao điểm dựa trên chiều dài tiêu chuẩn công nghiệp (ASME B16.9, ví dụ côn thu tiêu chuẩn dài $38\text{ mm} \div 61\text{ mm}$).
   - Khi gặp các phụ kiện vi sinh nhỏ gọn (như Côn thu Hy-Lok CR chỉ dài $26\text{ mm}$), đoạn ống hạ lưu bị cắt tỉa theo khoảng cách Node cũ, dẫn đến việc đầu nhỏ của côn thu không chạm tới đầu ống $1/4"$, tạo thành khe hở vật lý lớn trong không gian 3D.
2. **Thiếu khả năng kiểm soát danh sách cấu kiện trước khi dựng (Lack of Scanned Component Visibility)**:
   - Cửa sổ modal `PA_BUILD` (Build Studio GUI) chỉ hiển thị danh sách các tệp batch và trạng thái tóm tắt, người dùng không thể nhìn thấy bảng thống kê chi tiết các cấu kiện đã quét được (Van, Côn thu, Tê, Cút, Nút bịt) với các thông số kích thước danh định và tọa độ tương ứng.
3. **Thiếu cơ chế chỉnh sửa thông số linh hoạt (Lack of In-Modal Editability)**:
   - Người dùng không thể can thiệp hoặc điều chỉnh nhanh các thông số kích thước ($DN, OD, L, R, Tag$) của cấu kiện trên giao diện trước khi tạo khối 3D vào AutoCAD.
4. **Khối CAD vô danh và thiếu thông tin cổng kết nối (Anonymous Blocks & Missing Port Metadata)**:
   - Các đối tượng 3D trong AutoCAD được tạo ra dưới dạng Solid rời rạc hoặc tên khối chung chung, không mang mã ký hiệu bản vẽ (như `MV-4102`, `CR_1-2_1-4_HYLOK`) và không lưu trữ thông tin về các cổng kết nối (Port A, Port B nối tới cấu kiện nào).

---

## Quyết định Kiến trúc (Architectural Decisions)

Chúng tôi quyết định thiết lập bộ giải pháp kiến trúc đồng bộ gồm 3 trụ cột:

```
┌─────────────────────────────────────────────────────────────────────────────────────────────┐
│                   PORT-TO-PORT PIPELINE ASSEMBLY & COMPONENT INVENTORY                      │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TRỤ CỘT 1: KIẾN TRÚC LẮP RÁP CỔNG NỐI CỔNG (Port-to-Port Assembly Architecture)           │
│    - Mỗi cấu kiện sở hữu các Port vật lý: Tọa độ 3D, Vector pháp tuyến, Cỡ ống (DN, OD)     │
│    - Ghép nối topo PortOut -> PortIn giữa các linh kiện lân cận                             │
│    - Khoảng cách <= 5mm: Dính sát mặt cổng (Snap butts, 0 pipe spool)                       │
│    - Khoảng cách > 5mm: Điền kín đoạn ống thẳng (Start = PortA.At, End = PortB.At)          │
│    => TRIỆT TIÊU 100% KHE HỞ VẬT LÝ TRÊN TUYẾN ỐNG                                          │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TRỤ CỘT 2: BẢNG KIỂM KÊ CẤU KIỆN CHO PHÉP CHỈNH SỬA TRÊN MODAL (Build Studio DataGrid)    │
│    - Tích hợp DataGrid hiển thị: STT, Mã ID, Loại, Tag/Part No, DN, OD, Length/Radius,      │
│      Tọa độ tâm (X,Y,Z), Trạng thái Cổng kết nối                                            │
│    - Cho phép click đúp chỉnh sửa trực tiếp DN, OD, Length, Tag ngay trên bảng              │
│    - Tự động tính toán lại Port và sinh hình học theo thông số người dùng đã sửa            │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TRỤ CỘT 3: ĐÓNG GÓI KHỐI MANG MÃ BẢN VẼ & SIÊU DỮ LIỆU CỔNG NỐI TRONG AUTOCAD               │
│    - Tên Block: Đặt theo Tag bản vẽ / Part No (ví dụ: MV-4102, CR_1-2_1-4_HYLOK)            │
│    - Thuộc tính Block (Block Attributes) & XData: TAG, PART_NUMBER, DN, OD, LENGTH,         │
│      PORT_A (tọa độ & ID đối tượng nối), PORT_B, PORT_BRANCH                                 │
│    - Tra cứu và biên tập thuộc tính trực tiếp qua AutoCAD Properties Palette (Ctrl+1)       │
└─────────────────────────────────────────────────────────────────────────────────────────────┘
```

### 1. Kiến trúc Lắp ráp Cổng nối Cổng (`PortToPortAssembler` & `BuildPorts`)
- **Nguyên lý không hở (Zero-Gap Principle)**:
  - Thay vì để đoạn ống bị cắt tỉa độc lập ở 2 đầu mút bởi 2 node, đoạn ống được coi là một phụ kiện nối giữa 2 cổng:
    $$\text{Spool}.\text{Start} = \text{Port}_A.\text{At}, \quad \text{Spool}.\text{End} = \text{Port}_B.\text{At}$$
  - Khi hai cấu kiện được bố trí nối tiếp nhau (ví dụ Tê nối Côn thu, hoặc Côn thu nối Cút uốn):
    - Nếu $\|\text{Port}_A.\text{At} - \text{Port}_B.\text{At}\| \le 5.0\text{ mm}$: Hai cổng được coi là lắp ghép trực tiếp (*butt connection*), vị trí hai phụ kiện được dồn sát vào nhau và không sinh đoạn ống nối ngắn (*micro-pipe* rác).
    - Nếu khoảng cách $> 5.0\text{ mm}$: Tự động sinh đoạn ống điền kín từ mặt cổng A đến mặt cổng B với đường kính $OD$ tương ứng.

### 2. Bảng Kiểm kê Cấu kiện Quét được trong Giao diện Modal (`BuildStudioView.cs`)
- **Giao diện DataGrid chuyên nghiệp**:
  - Khi mở `PA_BUILD` ở chế độ Bản vẽ hiện hành (Active Drawing), hiển thị bảng DataGrid trực quan.
  - Cung cấp tính năng chỉnh sửa tại chỗ (*In-grid Editing*) cho các cột kích thước.
  - Tích hợp thanh tóm tắt kiểm đếm: số lượng ống, số lượng phụ kiện, kiểm tra khép kín (0 mối hở).

### 3. Đóng gói Khối mang Mã Bản vẽ trong AutoCAD (`AcadBuilder.cs`)
- **Quy chuẩn đặt tên Block**:
  - Ưu tiên: Mã thẻ bản vẽ (`Tag`, ví dụ `MV-4102`) $\to$ Mã phụ kiện nhà sản xuất (`PartNumber`, ví dụ `CR_1-2_1-4_HYLOK`) $\to$ Loại cấu kiện + DN (`RED_DN15xDN8`).
  - Tự động làm sạch các ký tự cấm của AutoCAD (`\ / : * ? " < > |` chuyển thành dấu gạch dưới `_` hoặc gạch ngang `-`).
- **Gắn thuộc tính kỹ thuật (Block Attributes)**:
  - Khởi tạo các `AttributeDefinition` tương ứng trên định nghĩa Block (`BlockTableRecord`) và gán giá trị cụ thể qua `AttributeReference` trên thực thể chèn (`BlockReference`).
  - Ghi nhận đầy đủ thông số kết nối cổng: `PORT_A`, `PORT_B`, `PORT_BRANCH` cùng định danh cấu kiện đối ứng (`MateIrId:MatePort`).

---

## Hệ quả Kiến trúc (Consequences)

### Tích cực (Positive)
- **Triệt tiêu hoàn toàn lỗi hở tuyến**: Loại bỏ vĩnh viễn các khe hở không mong muốn do sai lệch kích thước phụ kiện vi sinh hoặc ống đo đạc.
- **Trải nghiệm người dùng vượt trội**: Người dùng nhìn thấy tường minh 100% danh sách cấu kiện đã quét được ngay trên modal và có thể hiệu chỉnh kích thước theo ý muốn trước khi dựng hình.
- **Bản vẽ CAD chuẩn công nghiệp**: Mọi cấu kiện đều là Block mang mã thẻ bản vẽ rõ ràng, có thuộc tính thông minh hỗ trợ bóc tách khối lượng và kiểm tra mô hình.

### Đánh đổi (Trade-offs)
- Phải cập nhật lại giải thuật ghép nối hình học từ việc duyệt đoạn ống sang giải thuật duyệt đồ thị Cổng (Port Topology Graph).
- Cần bổ sung các lớp dữ liệu ViewModel và UI Controls cho bảng DataGrid trong `PipingAgent.UI`.
