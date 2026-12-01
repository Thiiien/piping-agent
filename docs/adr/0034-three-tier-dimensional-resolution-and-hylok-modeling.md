# ADR-0034: Three-Tier Dimensional Resolution Pipeline and Manufacturer Catalog Integration for Instrumentation Tubing (Quy trình Phân giải Kích thước 3 Tầng và Tích hợp Danh mục Nhà sản xuất cho Hệ thống Ống Đo đạc)

## Bối cảnh và Thách thức (Context & Problem Statement)

Khi kiểm tra mô hình 3D trong AutoCAD cho tuyến ống đo đạc `0.5"-T-AIR-001-S3H3-N`:
1. **Van hiển thị sai hình dạng nghiêm trọng (Valve Geometry Divergence)**:
   - Van bi đo đạc Hy-Lok `HB1H-4T-S316` ($1/4"$) trong AutoCAD bị dựng thành van công nghiệp cỡ lớn với hai đĩa mặt bích đỏ dày cộp (ASME B16.5) và tay quay vô lăng tròn 4 nan hoa ($120\text{ mm}$) thay vì van bi thân lục giác nhỏ gọn có tán rắc-co hạt bắp (compression nuts) và tay gạt đòn bẩy thẳng (lever handle).
2. **Kích thước đoạn uốn và đường kính ống downstream bị sai (Elbow & Downstream Pipe Size Divergence)**:
   - Trên bản vẽ có phụ kiện Côn thu thu từ $1/2"$ xuống $1/4"$ (`1/2" x 1/4" NS`).
   - Tuy nhiên, trước đây kích thước nhỏ ($DN8$, $OD = 6.35\text{ mm}$) không được lan truyền sang các đoạn ống hạ lưu, dẫn đến toàn bộ các đoạn ống và góc uốn phía sau côn thu vẫn giữ $DN15$ ($OD = 12.7\text{ mm}$) và bán kính uốn $R = 45.0\text{ mm}$ thay vì $R = 24.0\text{ mm}$ theo nhãn `BEND RADIUS 24`.
3. **Hiện tượng sinh van giả tại mũi tên tiếp nối (False Valve Hallucination)**:
   - Các mũi tên ký hiệu tiếp nối bản vẽ (`CONT'D ON DWG...`, `CONT'D ON 1"-GN2-039-S1B1-N(VENT)`) và nắp bịt đầu ống (`PLUG CPA 1/2"`) tại các đầu mút hở bị giải thuật nhận diện nhầm thành 3 van, làm tăng tổng số van trên tuyến từ 1 lên 4 van.
4. **Thiếu cơ chế tra cứu kích thước 3 tầng**:
   - Khi một thiết bị hoặc phụ kiện không có sẵn kích thước trên bản vẽ hoặc trong spec dự án, hệ thống chưa có cơ chế tra cứu động từ tài liệu kỹ thuật của nhà sản xuất (datasheet/OEM catalog) thông qua Agent và lưu trữ học được (Learned Catalog).

---

## Quyết định Kiến trúc (Architectural Decisions)

Chúng tôi thiết lập kiến trúc **Quy trình Phân giải Kích thước 3 Tầng (Three-Tier Dimensional Resolution Pipeline)** kết hợp chuẩn hóa mô hình hình học phụ kiện đo đạc:

```
┌─────────────────────────────────────────────────────────────────────────────────────────────┐
│                       THREE-TIER DIMENSIONAL RESOLUTION PIPELINE                            │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TẦNG 1: BẢN VẼ (Drawing Ground Truth)                                                      │
│    - Bóc tách nhãn text thực tế: "1/2" x 1/4" NS", "BEND RADIUS 24", "BEND RADIUS 45"        │
│    - Bảng kích thước chế tạo: CUT PIECE LIST, Tọa độ mốc E, N, EL                            │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TẦNG 2: DANH MỤC QUY CÁCH DỰ ÁN (Spec Catalog - data/catalog/*.json)                       │
│    - Tra cứu theo Part Number: "HB1H-4T", "CTA-8", "CTR-8-4", "CR-8-4", "CPA-8"             │
│    - Thông số chuẩn Hy-Lok: L=75.2 mm, BODY_OD=18 mm, STEM_H=23.2 mm, HANDLE_LEN=47 mm      │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│  TẦNG 3: AI AGENT RETRIEVAL & LEARNED CATALOG (data/catalog/learned-catalog.json)           │
│    - Tìm kiếm web / truy vấn datasheet tự động khi bản vẽ và spec chưa có kích thước        │
│    - Ghi nhận bền vững vào learned-catalog.json để tái sử dụng xuyên suốt toàn dự án        │
└─────────────────────────────────────────────────────────────────────────────────────────────┘
```

### 1. Mô hình hóa Van Bi Tubing Chuẩn Kỹ thuật (`TubeBallValve`)
- **Tạo danh mục [data/catalog/hylok-spec.json](file:///C:/Users/pvthien/source/piping-agent/data/catalog/hylok-spec.json)**:
  - Khai báo đầy đủ quy cách dòng van bi đo đạc Hy-Lok HB1H Series (HB1H-4T cho $1/4"$, HB1H-8T cho $1/2"$) và các đầu nối hạt bắp Union Tee (`CTA`), Reducing Tee (`CTR`), Reducer (`CR`), Plug (`CPA`).
  - Kích thước chính xác cho `HB1H-4T`: Chiều dài $L = 75.2\text{ mm}$, Thân trụ $\text{BODY\_OD} = 18.0\text{ mm}$, Cổ van $\text{STEM\_H} = 23.2\text{ mm}$, Tay gạt $\text{HANDLE\_LEN} = 47.0\text{ mm}$, Tán hạt bắp $\text{NUT\_OD} = 14.3\text{ mm}$, Lỗ thông $\text{ORIFICE} = 4.2\text{ mm}$.
- **Tạo danh mục bền vững [data/catalog/learned-catalog.json](file:///C:/Users/pvthien/source/piping-agent/data/catalog/learned-catalog.json)**:
  - Dành riêng cho Agent lưu trữ các linh kiện mới tìm kiếm từ datasheet ngoài thực tế.
- **Mô hình hóa ACIS Solid3d trong [AcadBuilder.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.AutoCAD/Builder/AcadBuilder.cs)**:
  - `TubeBallValve(...)`:
    1. Thân van trụ/lục giác nhỏ gọn giữa 2 đầu tán rắc-co (`CreateFrustum` với `bodyOd`).
    2. Hai đầu tán rắc-co hạt bắp (`nutOd / 2`, chiều dài $12\text{ mm}$).
    3. Trục cổ van thẳng đứng (`stemH`).
    4. Tay gạt đòn bẩy phẳng nằm ngang (`Box` kích thước $\text{handleLen} \times 12\text{ mm} \times 3\text{ mm}$) song song với trục ống khi mở.
  - Loại bỏ 100% đĩa bích công nghiệp và tay quay vô lăng tròn khi dựng van tubing.
  - Bổ sung cơ chế phòng vệ (Defensive Guard): Bất kỳ van nào nằm trên đường tubing (`IsTubing(c.LineTag)`) hoặc có thuộc tính `compression`/`NUT_OD` đều được định tuyến về `TubeBallValve`, không bao giờ rơi vào `FlangedValve`.

### 2. Loại bỏ Ký hiệu Van Giả tại Tiếp nối Bản vẽ (False Valve Elimination)
- Trong [SymbolClassifier.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/SymbolClassifier.cs):
  - `ClassifyTerminal`:
    - Phân tích văn bản lân cận đầu hở: Nếu chứa `CONT'D`, `CONTINUE`, `DWG`, `VENT` $\to$ phân loại thành `open_end` (tiếp nối bản vẽ), tuyệt đối không nhận diện thành van.
    - Nếu chứa `PLUG`, `CPA`, `CLOSED` $\to$ phân loại thành `plug` (nắp bịt).
    - Chỉ gán `valve` khi có nhãn van rõ ràng (`MV-`, `VALVE`, `V-`, `HB1H`).
- Trong [IsoGraph.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/IsoGraph.cs):
  - `DetectTerminalFittings`: Bỏ qua các điểm đầu hở là `open_end` hoặc `plug`, loại bỏ hoàn toàn 3 van ảo tại các mũi tên tiếp nối.

### 3. Nhận diện Côn thu & Lan truyền Cỡ ống Hạ lưu (Reducer & Downstream DN Propagation)
- Trong [SymbolClassifier.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/SymbolClassifier.cs):
  - `ClassifyBridged`: Quét nhãn phân số inch cạnh hình thang `(1/2|1/4|3/8|3/4|1/8|1) x (1/2|1/4|3/8|3/4|1/8|1)` để trích xuất $DN15 \times DN8$ trực tiếp từ nhãn bản vẽ `1/2" x 1/4" NS`.
- Trong [IsoGraph.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Iso/IsoGraph.cs):
  - **Điều chỉnh thứ tự thực thi trong `ToModel`**:
    - Chạy nhận diện phụ kiện nối (`InferBridgedComponents`) và phụ kiện đầu mút (`InferTerminalComponents`) **trước** khi gom chuỗi chạy (`Chains(r)`).
    - Lan truyền `dnSmall = 8` (`PropagateDn`) sang toàn bộ các đoạn ống hạ lưu phía sau côn thu.
  - **Phân tách Run theo cỡ ống**:
    - Trong `Chains(r)`: Bổ sung điều kiện `if (o.Dn > 0 && cur.Dn > 0 && o.Dn != cur.Dn) continue;`. Đoạn ống $DN15$ và đoạn ống $DN8$ bị phân tách độc lập tại côn thu, tạo thành hai Run riêng biệt.
  - **Bán kính uốn co hạ lưu**:
    - Khi đoạn ống hạ lưu mang $DN8$ ($OD = 6.35\text{ mm}$), co uốn `node-005` nhận $DN8$ và áp dụng chuẩn xác bán kính uốn $R = 24.0\text{ mm}$ (`BEND RADIUS 24`).
- Trong [BuildPlanExtras.cs](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Core/Build/BuildPlanExtras.cs):
  - Khử trùng lặp cấu kiện côn thu giữa nút topo (`NodeKind.Reducer`) và cấu kiện hình học từ bản vẽ (`comp-001`).

---

## Kết quả Đạt được & Kiểm chứng (Consequences & Verification)

1. **Số lượng cấu kiện chuẩn xác**:
   - Toàn bộ tuyến `0.5"-T-AIR-001-S3H3-N` chỉ còn đúng **2 cấu kiện thực tế**:
     - `comp-001`: Côn thu `reducer` $DN15 \times DN8$ ($OD = 12.7\text{ mm} \times 6.4\text{ mm}$, $L = 26.0\text{ mm}$).
     - `comp-002`: Van bi đo đạc `tube_ball_valve` $DN8$ ($L = 75.2\text{ mm}$, Hy-Lok `HB1H-4T-S316`).
   - 3 van giả tại các mũi tên tiếp nối `CONT'D ON DWG` và nắp bịt `PLUG` bị triệt tiêu hoàn toàn.
2. **Kích thước hình học & mô hình 3D hoàn hảo**:
   - Côn thu thu từ $12.7\text{ mm}$ xuống $6.4\text{ mm}$.
   - Đoạn ống phía sau côn thu có đường kính ngoài $OD = 6.4\text{ mm}$ ($1/4"$).
   - Co uốn trên nhánh $1/4"$ có bán kính $R = 24.0\text{ mm}$ (khớp nhãn `BEND RADIUS 24`).
   - Co uốn trên nhánh $1/2"$ có bán kính $R = 45.0\text{ mm}$ (khớp nhãn `BEND RADIUS 45`).
   - Van bi `comp-002` được vẽ dạng van bi đo đạc nhỏ gọn với hai đầu tán hạt bắp, cổ van và tay gạt thẳng (lever handle). Hoàn toàn không còn mặt bích công nghiệp to bản hay vô lăng tròn.
3. **Bộ kiểm thử tự động toàn diện**:
   - 341/341 bài kiểm tra (unit tests) trên toàn bộ giải pháp (`Iso.Tests`, `Core.Tests`, `Agent.Tests`, `Dxf.Tests`, `Architecture.Tests`) đều đạt 100% Passed.
4. **Đóng gói & cài đặt plug-in AutoCAD**:
   - Đã biên dịch Release và cài đặt gói bundle vào `%APPDATA%\Autodesk\ApplicationPlugins\PipingAgent.bundle` với đầy đủ các tệp spec mới (`hylok-spec.json`, `learned-catalog.json`).
