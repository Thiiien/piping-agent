# ADR-19: Declarative Zero-Code Component Modeling and 3D Primitive Recipes (Mô hình hóa Cấu kiện Không Cần Viết Code và Công thức Khối Cơ bản 3D)

## Bối cảnh và Thách thức

Khi mở rộng hệ thống dựng hình 3D cho các cấu kiện đường ống (`Pipe`, `Flange`, `Elbow`, `Tee`, `Valve`), việc viết các hàm C# chuyên biệt (như `AcadBuilder.Pipe`, `AcadBuilder.Elbow`,...) dễ dẫn tới nguy cơ **thắt nút cổ chai (code bottleneck)**:
- Mỗi khi xuất hiện một phụ kiện công nghiệp mới (ví dụ: bẫy hơi *Steam Trap*, lọc chữ Y *Y-Strainer*, kính quan sát *Sight Glass*, van an toàn *Relief Valve*, ống mềm co giãn *Expansion Joint*, hay các cụm van đo *Instrument Manifold*), kỹ sư sẽ không thể tự định nghĩa nếu hệ thống bắt buộc phải có code C# tương ứng.
- Mặt khác, trong ngành thiết kế đường ống nhà máy (AutoCAD Plant 3D, PDMS, SP3D), thực tế các tổng thầu và công ty thiết kế luôn sở hữu kho thư viện Block DWG 2D/3D sẵn có, hoặc bảng thông số catalog chi tiết.

## Quyết định Thiết kế (Decisions)

Hệ thống thiết lập **3 tầng kiến trúc mở rộng không cần code (Zero-Code Extensibility)**:

### 1. Tầng 1: Ưu tiên Thư viện Block Dự án (Project Block Library - High Priority)
- Khi công ty hoặc dự án có phụ kiện mới, kỹ sư chỉ cần lưu Block 2D/3D của phụ kiện đó vào bản vẽ mẫu (DWG Template) hoặc kho block của dự án.
- Khi nhận lệnh, AI Agent tự động tìm kiếm trong bảng `BlockTable` của bản vẽ hiện hành theo mã kiểu (`op.Subtype`) hoặc nhãn (`op.Tag` / `op.ComponentType`).
- Nếu tìm thấy block, Agent chèn ngay `BlockReference` với tọa độ, trục xoay và tỷ lệ tương ứng mà **không cần viết bất kỳ dòng code C# nào**.

### 2. Tầng 2: Mẫu Cấu kiện Khai báo bằng JSON (Declarative JSON Primitive Recipes)
- Nếu bản vẽ chưa có Block, hệ thống cho phép định nghĩa hình học 3D của phụ kiện mới ngay trong tệp Spec/Catalog JSON thông qua danh sách khối cơ bản (CSG Primitives: `cylinder`, `cone`, `box`, `torus`, `sphere`) tương tự kiến trúc thiết bị `Equipment`:
  - Mỗi khối cơ bản được tham số hóa từ các biến kích thước của catalog ($L, OD, H, tf, ...$).
  - Bộ dựng hình `AcadBuilder.Primitive` sẽ tự động ghép nối và thực hiện phép toán Boole (`BooleanOperationType.BoolUnite`) để tạo thành khối rắn 3D (`Solid3d`) thống nhất.
- Kỹ sư có thể tạo ra bất kỳ phụ kiện 3D phức tạp nào chỉ bằng việc bổ sung tệp JSON cấu hình vào thư mục `catalogs/`.

### 3. Tầng 3: Khối bao Tham số Dự phòng (Parametric Envelope Fallback)
- Khi gặp phụ kiện hoàn toàn mới mà kỹ sư **chưa kịp tạo Block** và **chưa kịp viết công thức JSON**, hệ thống kích hoạt cơ chế sinh khối bao hình trụ/hộp chuẩn theo khoảng cách hai cổng kết nối ($L$) và đường kính ngoài ($OD$) tra từ bảng Spec.
- Đảm bảo tuyến ống 3D luôn kín mạch, không bị đứt đoạn, bảo toàn kết nối cổng (Ports) và bóc tách khối lượng (MTO) chính xác.

### 4. Đấu nối trực tiếp vào `PA_ASK` và nhận diện 3D tự động
- Đấu nối toàn bộ năng lực dựng 3D ACIS Solid (`Solid3d`) vào các thao tác `add_pipe`, `add_flange`, `add_elbow`, `add_tee`, `add_valve`, `add_component`.
- Khi người dùng dùng các từ khóa liên quan đến 3D (*"3D"*, *"khối 3D"*, *"solid"*, *"mô hình 3D"*), AI Agent tự động chuyển chế độ sang `mode = "3D"`.
- Khi dựng 3D, hệ thống tự động thiết lập góc nhìn trục đo SW Isometric và chế độ hiển thị Shaded nếu bản vẽ đang ở 2D Top View phẳng để kỹ sư nhìn thấy ngay khối 3D trực quan.

## Hệ quả & Lợi ích
- **Không phụ thuộc lập trình viên:** Kỹ sư nhà máy tự mở rộng catalog và phụ kiện mới 100% qua file JSON và Block DWG.
- **Tính liên tục & Tin cậy cao:** Mô hình 3D luôn được dựng hoàn chỉnh, không bao giờ bị lỗi ngắt quãng hay từ chối vẽ.
- **Tương thích toàn diện:** Tương thích cả bản vẽ 2D Layout, Isometric ISOGEN và mô hình 3D Plant.
