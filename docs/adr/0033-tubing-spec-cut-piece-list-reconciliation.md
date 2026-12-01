# ADR-0033: Tubing Spec Catalog, Cut Piece List Reconciliation, and Non-Flanged Fitting Modeling (Danh mục Quy chuẩn Ống Tubing, Điều hòa Bảng Đoạn Cắt và Mô hình hóa Phụ kiện Không Mặt Bích)

## Bối cảnh và Thách thức

Trong các bản vẽ Isometric thực tế cho hệ thống ống đo đạc / khí nén thiết bị (Instrument Piping / Small Bore Tubing) như bản vẽ `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`:
1. **Độ lệch kích thước nghiêm trọng do văn bản SHX bị phân rã (SHX Vector Text Divergence)**:
   - Toàn bộ số đo milimét dọc tuyến và bảng kích thước cắt thực tế (**CUT PIECE LIST**) cùng các tọa độ mốc ($E 83, N 1675, EL +875$) bị phần mềm CAD nổ thành các nét vẽ vector (line/poly/arc) thay vì đối tượng văn bản TrueType.
   - Trình phân tích PDF thông thường không trích xuất được số đo, dẫn đến việc kích hoạt cơ chế dự phòng `length = PaperLength * 10.0`. Tuyến ống bị kéo dãn từ kích thước thật $\approx 0.8\text{ m}$ lên hơn $11.8\text{ m}$ (sai lệch hơn 10 lần).
2. **Sai lệch đường kính ngoài ống (OD Divergence)**:
   - Tuyến mang mã hiệu `0.5"-T-AIR-001-S3H3-N`. Ký tự `T-` thể hiện đây là đường ống **Tubing** (thép không gỉ đo đạc ASTM A269/A632, đường kính ngoài $1/2" \to OD = 12.7\text{ mm}$ và $1/4" \to OD = 6.35\text{ mm}$).
   - Hệ thống trước đây chỉ áp dụng danh mục ống công nghệ hàn ASME B36.10, tự động gán $DN15 \to OD = 21.7\text{ mm}$ và $DN8 \to OD = 13.7\text{ mm}$, khiến mô hình 3D thô kệch và sai lệch chuẩn cơ khí chế tạo.
3. **Mặt bích công nghiệp cồng kềnh trên van tubing (Flange Bloat)**:
   - Các van trên tuyến tubing là van bi nối hạt bắp/ren chuẩn dụng cụ (Hy-Lok Tube Ball Valve series HB1H-4T-S316). Tuy nhiên, `BuildPlan` trước đây mặc định sinh ra hai đĩa mặt bích công nghiệp ASME B16.5 to bản ($OD = 89\text{ mm}$, dày $11.5\text{ mm}$, bu lông $M12$), nuốt trọn toàn bộ đoạn ống và va chạm trực tiếp với các phụ kiện lân cận.
4. **Phụ kiện co hàn cút đúc đè bẹp đoạn uốn tubing (Elbow Weld vs Tube Bend)**:
   - Bản vẽ ghi rõ `BEND RADIUS 45` và `BEND RADIUS 24`, nghĩa là tuyến ống được uốn nguội trực tiếp trên máy uốn (tube bender). Việc áp dụng cút hàn đúc sẵn ASME B16.9 với bán kính ngắn $R = 22.0\text{ mm}$ cùng kích thước tê hàn $C = 25\text{ mm}$ đã chiếm hết chiều dài của các đoạn ống ngắn (ví dụ đoạn $20\text{ mm}$ bị thụt cắt $22\text{ mm}$ dẫn tới lỗi âm độ dài).

---

## Quyết định Thiết kế (Decisions)

Chúng tôi thiết lập và hoàn thiện 4 trụ cột kỹ thuật chuyên biệt cho hệ thống ống Tubing:

```
┌─────────────────────────────────────────────────────────────────────────────────────────────┐
│                       TUBING RECONSTRUCTION & MODELING PIPELINE                            │
├──────────────────────────────────────────────┬──────────────────────────────────────────────┤
│       OCR RECONSTRUCTION & RECONCILIATION    │             TUBING SPEC CATALOG              │
│  - Bóc tách nét vẽ SHX thành OCR JSON        │  - Spec: data/catalog/astm-tubing.json       │
│  - Nhận diện tọa độ mốc: E, N, EL            │  - DN15 -> OD 12.7 mm, DN8 -> OD 6.35 mm     │
│  - Khớp chiều dài theo CUT PIECE LIST        │  - Nhận diện tự động: IsTubing(tag, spec)   │
├──────────────────────────────────────────────┼──────────────────────────────────────────────┤
│       COMPACT NON-FLANGED TUBE VALVES        │        TUBE BENDS & COMPACT UNIONS           │
│  - Loại bỏ mặt bích công nghiệp B16.5        │  - Bán kính uốn: R=45 mm (DN15), R=24 mm     │
│  - Thân lục giác/trụ gọn: BODY_OD = 22 mm    │  - Bù góc đảo hướng: 180° - 135° = 45°      │
│  - Côn thu tubing: OD 12.7x6.35 mm, L=35 mm  │  - Thụt cắt tê Union: C = M = 14 mm / 10 mm  │
└──────────────────────────────────────────────┴──────────────────────────────────────────────┘
```

### 1. Trích xuất và điều hòa số đo từ CUT PIECE LIST & Tọa độ mốc
- **Bộ nạp OCR tự động (`IsoPdfReader`)**: Tự động phát hiện và đọc tệp companion `.ocr.json` (sinh bởi RapidOCR/VLM Vision) nằm cùng thư mục với tệp PDF nguồn.
- **Phân rã token kép**: Hỗ trợ tách các chuỗi dính liền như `E 83`, `N 1675`, `EL +875` để bóc tách chính xác tọa độ trắc địa neo gốc (Root Anchor: $X=83.0, Y=1675.0, Z=875.0$).
- **Nguyên tắc kích thước thật**: Chiều dài ống lấy trực tiếp từ bảng CUT PIECE LIST ($71\text{ mm}, 269\text{ mm}, 286\text{ mm}, 170\text{ mm}$) và các kích thước đo trục đo. Tuyệt đối không kích hoạt `PaperLength * 10.0` khi mô hình đã có dữ liệu số đo thực tế.

### 2. Danh mục quy chuẩn Tubing (`astm-tubing.json`)
- Tạo danh mục kỹ thuật chuẩn [data/catalog/astm-tubing.json](file:///C:/Users/pvthien/source/piping-agent/data/catalog/astm-tubing.json) cho ống thép không gỉ đo đạc ASTM A269/A632:
  - $DN6 \to OD = 3.18\text{ mm}$ ($1/8"$)
  - $DN8 \to OD = 6.35\text{ mm}$ ($1/4"$)
  - $DN10 \to OD = 9.53\text{ mm}$ ($3/8"$)
  - $DN15 \to OD = 12.7\text{ mm}$ ($1/2"$)
  - $DN20 \to OD = 19.05\text{ mm}$ ($3/4"$)
  - $DN25 \to OD = 25.4\text{ mm}$ ($1"$)
- Bổ sung hàm nhận diện `ComponentDims.IsTubing(lineTag, standard)`: Tự động phân loại dựa trên tiền tố Line Tag (`T-`, `TUB-`, `INSTRUMENT`) hoặc quy cách Spec (`ASTM-TUBING`).

### 3. Mô hình hóa Van Bi Tubing Không Mặt Bích (`tube_ball_valve`)
- Trong `BuildPlanExtras.cs`, khi phát hiện van trên tuyến Tubing:
  - Chuyển đổi mã loại linh kiện từ `valve` sang `tube_ball_valve`.
  - Loại bỏ hoàn toàn các thuộc tính mặt bích công nghiệp (`D`, `T`).
  - Gán kích thước thân van nhỏ gọn phù hợp với Hy-Lok HB1H: `BODY_OD = 22.0\text{ mm}`, `BODY_LEN = 55.0\text{ mm}`, `HANDLE_LEN = 45.0\text{ mm}`.
  - Phụ kiện Côn thu trên ống Tubing áp dụng chiều dài thu gọn ($L = 35.0\text{ mm}$) và đường kính ngoài thực tế $OD_{\text{large}} = 12.7\text{ mm}, OD_{\text{small}} = 6.35\text{ mm}$.

### 4. Đoạn Uốn Ống Tubing (Tube Bends) và Thụt Cắt Tê Thu Gọn
- **Bán kính uốn (Bend Radius)**: `GraphBuilder.ApplyElbow` phát hiện tuyến tubing và áp dụng bán kính uốn chuẩn chế tạo:
  - $DN15 \to R = 45.0\text{ mm}$ (khớp với nhãn `BEND RADIUS 45` trên bản vẽ).
  - $DN8 \to R = 24.0\text{ mm}$ (khớp với nhãn `BEND RADIUS 24` trên bản vẽ).
  - Bỏ qua nhãn `BEND RADIUS` trong quá trình gán chiều dài đoạn ống (`AssignDimensions`), tránh ngộ nhận số bán kính là chiều dài ống.
- **Xử lý góc bù (Complementary Angle)**: Khi góc kẹp giữa hai vector hướng là góc tù ($135^\circ$), hệ thống quy đổi về góc lệch uốn thực tế $\theta = 180^\circ - 135^\circ = 45^\circ$, giúp độ thụt cắt đầu co uốn đạt giá trị chính xác $T = R \cdot \tan(22.5^\circ) \approx 18.6\text{ mm}$ thay vì $108.6\text{ mm}$.
- **Thụt cắt Tê Tubing (Compact Union Tee)**: Điều chỉnh khoảng cách tâm đến đầu kết nối của tê hạt bắp về $14\text{ mm}$ ($DN15$) và $10\text{ mm}$ ($DN8$) thay vì $25\text{ mm}$ của tê hàn B16.9, bảo đảm không nuốt trọn các đoạn ống ngắn.

---

## Hệ quả & Đánh giá (Consequences)

1. **Độ chính xác hình học**: Mô hình 3D của tuyến `0.5"-T-AIR-001-S3H3-N` trong AutoCAD có kích thước thực chuẩn milimét $\approx 100\text{ mm} \times 230\text{ mm} \times 266\text{ mm}$, đường kính ống chuẩn $12.7\text{ mm}$ và $6.35\text{ mm}$, khớp hoàn toàn với bản vẽ thiết kế và CUT PIECE LIST.
2. **Hình thức trực quan**: Van bi được dựng nhỏ gọn không mặt bích, tay gạt thanh mảnh, không còn tình trạng hai đĩa bích màu đỏ to tướng nuốt trọn đường ống.
3. **Tính tương thích ngược**: Toàn bộ 341 bài kiểm tra tự động (unit tests) của toàn bộ giải pháp từ Core, Iso, Dxf đến Agent đều vượt qua 100%, không phá vỡ logic xử lý ống hàn công nghiệp ASME B36.10/B16.5 trước đây.
