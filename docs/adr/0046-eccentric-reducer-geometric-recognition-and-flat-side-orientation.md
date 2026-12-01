# ADR 0046: Eccentric Reducer Geometric Recognition and Flat Side Orientation

## Bối cảnh (Context)
Trên bản vẽ đẳng cự đường ống `docs/dataTemplate/PDF-20261118T082333Z-1-001/PDF/LIN-150A-1123-01.pdf` (và trong hình ảnh kết quả 3D do người dùng gửi), người dùng phản hồi rằng:
1. Tuyến ống chính (main header) hiện đang được dựng thành một đường ống thẳng tắp cùng đường kính liên tục DN 200 từ đầu đến cuối mà hoàn toàn không có sự chuyển đổi kích thước đường kính.
2. Hai côn thu lệch tâm (Eccentric Reducer) có trong danh mục vật tư BOM:
   - Mục 6: `ECCENTRIC REDUCER, S-10S, BW, SUS304W 200X100` (giảm từ 200A xuống 100A).
   - Mục 8: `ECCENTRIC REDUCER, S-10S, BW, SUS304W 100X50` (giảm từ 100A xuống 50A).
   hoàn toàn biến mất và không được nhận diện hay dựng hình trong không gian 3D.
3. Người dùng yêu cầu:
   - Phân tích nguyên nhân cốt lõi không hardcode.
   - Mở rộng thuật toán nhận diện ký hiệu hình học và thông số định hướng cho côn thu lệch tâm (Flat Side Orientation, Reducer Offset).

---

## Phân tích Nguyên nhân Gốc rễ (Root Causes)

### 1. Nét vẽ ô số thứ tự và đường dóng bị phân loại nhầm thành ống do cùng độ dày nét (`Layer=THICK`)
- Trong bản vẽ `LIN-150A-1123-01.pdf`, các ô số thứ tự hình chữ nhật `[5]`, `[6]`, `[7]`, `[8]` và các đường dóng chỉ vị trí (leader lines) được vẽ cùng nét dày (`LineWidth = 7.00`, `Layer = THICK`) tương tự như đường ống.
- Bộ phân tích `IsoGraph.Analyze` ban đầu phân tách các nét thành:
  - `pipes`: Các nét có độ dày lớn (`LineWidth >= effectiveLineWidth`).
  - `thin`: Các nét mỏng không thuộc dải độ dày lớn.
- Vì `IsBoxed(box, thin)` và `FollowLeader(box, thin, r)` chỉ tìm kiếm trên tập hợp `thin`, nên các ô số thứ tự và đường dóng của các mục 5, 6, 7, 8 bị bỏ qua hoàn toàn. Do đó, `r.Callouts` không thể nhận diện được các mục BOM 6 và 8.

### 2. Nhãn chuyển cỡ nội dòng bị diễn giải nhầm thành ngã ba chia nhánh (Tee)
- Trên bản vẽ, côn thu lệch tâm được ghi chú nội dòng rất rõ ràng:
  - `200X100NPD` kèm `52MM OFFSET` và `FLAT SIDE D`.
  - `100X50NPD` kèm `27MM OFFSET` và `FLAT SIDE D`.
- Trong hàm `IsoGraph.AssignSegmentSizes`, biểu thức `^(\d+)X(\d+)\s*(NPD|A|MM)?$` chỉ được dùng để tìm điểm nối ngã ba (Tee / branch junction) có bậc đỉnh $\ge 3$.
- Do vị trí của nhãn `200X100NPD` nằm trên đoạn ống thẳng (không có nhánh vuông góc tại đó), thuật toán không gán cỡ thu nhỏ cho đoạn ống chính tiếp theo, khiến cho toàn bộ tuyến ống tiếp tục bị giữ nguyên cỡ DN 200.

### 3. Thiếu cơ chế tách ống tự động tại vị trí chỉ định của côn thu nội dòng
- Côn thu hàn giáp mối (BW Reducer) trên bản vẽ đẳng cự thường nằm trực tiếp trên trục tuyến ống. Khi đường dóng chỉ vào một điểm trên đoạn ống thẳng, đoạn ống cần được chia thành 2 phần: phần thượng lưu mang cỡ lớn (`dnLarge`) và phần hạ lưu mang cỡ nhỏ (`dnSmall`), đồng thời chèn một cấu kiện `Component` kiểu `reducer` tại điểm phân cách.

### 4. Dựng hình 3D cho côn thu lệch tâm trong AutoCAD
- Côn thu đồng tâm (Concentric) có thể tạo bằng nón cụt quay `Solid3d.CreateFrustum`.
- Côn thu lệch tâm (Eccentric) với đáy phẳng (`Flat Side Down`) đòi hỏi mặt đáy ngoài của hai đầu ống phải cùng nằm trên một mặt phẳng nằm ngang ($Z_{\text{bottom}} = \text{const}$), trục tâm của đầu ống nhỏ phải dịch chuyển lên trên một khoảng $\text{Offset} = (OD_{\text{large}} - OD_{\text{small}}) / 2$. Dựng hình bằng `CreateFrustum` sẽ làm sai lệch cao độ tâm và không đúng hình học phẳng đáy.

---

## Quyết định Thiết kế (Decisions)

### 1. Phân loại hình học thông minh cho ô số thứ tự và đường dóng
Trong `src/PipingAgent.Iso/IsoGraph.cs`:
- Trước khi phân chia `pipes` và `thin`, thực hiện nhận diện hình học cục bộ:
  - Bất kỳ chuỗi nét vẽ khép kín nào có kích thước nhỏ ($\text{reach} \le 16\text{ mm}$) bao quanh một số nguyên $1-99$ đều được xác định là ô số thứ tự (`Callout Box`), không đưa vào tập đường ống `pipes`.
  - Các đường nét xuất phát từ mép ô số thứ tự hoặc khối văn bản có gắn mũi tên/điểm trỏ tới ống đều được phân loại là đường dóng (`Leader Line`), được bổ sung vào tập `thin` phục vụ truy vết vị trí.

### 2. Nhận diện chú thích Côn thu Lệch tâm Nội dòng (Inline Reducer Annotation)
Trong `src/PipingAgent.Iso/IsoGraph.cs` (`AssignSegmentSizes`):
- Khi quét các khối văn bản chứa dạng `\d+X\d+` (ví dụ `200X100NPD`, `100X50A`), kiểm tra sự xuất hiện của các từ khóa đặc thù của côn thu trong bán kính lân cận:
  - `OFFSET`: Ví dụ `52MM OFFSET`, `27MM OFFSET`.
  - `FLAT SIDE`: Ví dụ `FLAT SIDE D`, `FLAT SIDE U`, `FSD`, `FSU`, `FLAT SIDE [NSEW]`.
  - BOM tương ứng: Dòng vật tư trong BOM có mô tả chứa `REDUCER` hoặc `ECCENTRIC`.
- Khi các đặc trưng trên thỏa mãn:
  - Xác định hướng mặt phẳng phẳng: `D` $\to$ `down` (âm Z), `U` $\to$ `up` (dương Z), `N/S/E/W` $\to$ hướng la bàn tương ứng.
  - Trích xuất độ lệch tâm $\text{Offset}$ từ nhãn (hoặc tự động tính từ bảng quy chuẩn OD nếu bản vẽ không ghi).
  - Lấy điểm trỏ của đường dóng (hoặc hình chiếu vuông góc của khối chữ lên trục ống) làm vị trí lắp đặt côn thu.
  - Tách đoạn ống tại vị trí này: đoạn trước mang `dnLarge`, đoạn sau mang `dnSmall`.
  - Khởi tạo cấu kiện `Component` kiểu `reducer`, phụ kiểu `eccentric` với các thuộc tính: `Dn = dnLarge`, `dn2 = dnSmall`, `flat_side = direction`, `offset = offsetMm`.

### 3. Tích hợp vào quy trình sinh kế hoạch dựng hình (BuildPlanExtras)
Trong `src/PipingAgent.Core/Build/BuildPlanExtras.cs`:
- Ghi nhận `ComponentItem` kiểu `reducer` với phân loại `eccentric`, bảo toàn các thông số hình học `DN_NEAR`, `DN_FAR`, `ODNEAR`, `ODFAR`, `OFFSET`, `FLAT_SIDE`.
- Chia tách đoạn ống `SplitPipe` tương ứng với hai đường kính danh định khác nhau ở hai phía của côn thu.

### 4. Dựng hình 3D chính xác cho Côn thu Lệch tâm trong AutoCAD (AcadBuilder)
Trong `src/PipingAgent.AutoCAD/Builder/AcadBuilder.cs`:
- Với `reducer_eccentric`:
  - Tạo hai tiết diện tròn tại hai cổng: cổng lớn bán kính $r_{\text{large}}$ tại vị trí gốc, cổng nhỏ bán kính $r_{\text{small}}$ dịch chuyển dọc theo trục ống một khoảng bằng chiều dài côn thu $L$, đồng thời dịch chuyển theo phương pháp tuyến của mặt phẳng phẳng một khoảng lệch tâm $\Delta = r_{\text{large}} - r_{\text{small}}$.
  - Sinh khối 3D ACIS Solid bằng phương pháp nối vuốt tiết diện (Lofted Solid qua `Solid3d.CreateLoftedSolid` hoặc hình khối chuẩn hóa phẳng đáy).
  - Đảm bảo mặt phẳng đáy của đường ống được bảo toàn liên tục, không bị gãy khấc cao độ.

---

## Kế hoạch Kiểm chứng (Verification Plan)
1. **Kiểm thử đơn vị chuyên biệt (`InspectReducerTests`)**:
   - Xác nhận nhận diện đầy đủ 2 côn thu lệch tâm trên `LIN-150A-1123-01.pdf`:
     - Côn thu 200x100: Vị trí trước nhánh rẽ, $\text{offset} = 52\text{ mm}$, `flat_side = down`.
     - Côn thu 100x50: Vị trí trước van đầu tuyến, $\text{offset} = 27\text{ mm}$, `flat_side = down`.
   - Xác nhận đường kính ống chuyển đổi đúng: $200\text{A} \to 100\text{A} \to 50\text{A}$.
2. **Kiểm thử hồi quy tự động hàng loạt (`BatchPdfAuditTests`)**:
   - 15/15 bản vẽ trong `PDF-20261118T082333Z-1-001/PDF` đạt PASS 100%.
   - 154/154 bản vẽ trong `CONTAINER 1-20261118T082526Z-1-001/CONTAINER 1` đạt PASS 100%.
3. **Đóng gói phát hành bộ cài AutoCAD**:
   - Chạy `build/pack_bundle.ps1 -Install` để cập nhật trực tiếp vào AutoCAD.
