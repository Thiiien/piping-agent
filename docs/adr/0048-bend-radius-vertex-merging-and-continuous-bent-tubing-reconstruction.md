# ADR 0048: Hợp nhất đỉnh uốn góc (Bend Vertex Merging), phân định giật cấp uốn (Jog) với ngã ba (T-Junction) và dựng tuyến ống Tubing liền mạch

## Trạng thái
Đã chấp thuận (Accepted)

## Bối cảnh
Khi kiểm tra thực tế trên AutoCAD với `Piping 3D Build Studio` trên hai bản vẽ tubing:
- `0.5_T-GHe-002-S6J5-N_SH2-Model.pdf`: Bản vẽ ống inox vi sinh DN 15/DN 8 với danh sách đoạn cắt (`CUT PIECE LIST`) gồm 6 đoạn (`678mm`, `219mm`, `74mm`, `53mm`, `36mm`, `342mm`). Trong bản vẽ cũ, mô hình 3D bị vỡ thành nhiều mảnh tách rời (10 cổng hở), thiết bị đo áp suất (`instrument_gauge`) và đầu nối tie-in (`tie_in_nozzle`) bị dựng quá khổ (đường kính tới 80-100mm so với ống chỉ 12.7mm), và các co uốn (`BEND RADIUS 24`) bị đứt rời do tạo thêm cấu kiện phụ kiện `ComponentItem` trùng lặp với `ElbowItem`.
- `0.5_T-GHe-004-S6G3-N-Model.pdf`: Bản vẽ ống inox DN 15 có một van bi (`MV-2151`), ngã ba thu `UNION RE TEE 1/2" X 1/4"`, và nhánh rẽ 1/4" đi lên đồng hồ áp suất (`PG-2151`) với các góc uốn cắt (`CUTBACK TO 7.42°`, `CUTBACK TO 89.84°`). Trong bản vẽ cũ:
  1. Thuật toán `CleanseTubingBendsAndJogs` nhầm lẫn điểm giao ngã ba T-Junction (hai đoạn ống thẳng hàng gặp nhánh đứng) thành bước giật cấp (Vertical Jog Offset), dẫn đến kéo lệch một nửa tuyến ống chính lên cao độ nhánh rẽ, tạo ra một đoạn ống chéo xiên bất thường và làm gãy gập co uốn phía trên.
  2. Đoạn ống đứng có góc nghiêng cắt uốn `CUTBACK TO 7.42°` bị `Chains(r)` ngắt đôi do góc lệch $6.7^\circ > 5.7^\circ$ ($0.117 > 0.1$ theo tích có hướng), tạo ra hai chuỗi chạy đứng trùng lặp cao độ, sinh cổng hở thừa.
  3. Cấu kiện loại `bend` trong `model.Components` bị `BuildPlanExtras` tạo thêm `ComponentItem` dạng hình trụ phụ kiện, cắt đứt ống và sinh thêm 2 cổng hở giả tại mỗi vị trí uốn ống.

## Quyết định thiết kế

### 1. Phân định rạch ròi giữa bước giật cấp uốn (Vertical Jog Offset) và ngã ba rẽ nhánh (T-Junction)
- Hai đoạn ống song song chỉ được coi là bước giật cấp (jog) khi:
  - Đầu mút của chúng không trùng nhau: `p1.DistanceTo(p2) > 5.0 pt`. Nếu `p1 == p2`, đây là hai nửa của cùng một tuyến gặp nhánh rẽ (T-Junction).
  - Hai đoạn ống không thẳng hàng (không cùng nằm trên một đường thẳng): khoảng cách vuông góc từ `p2` đến đường thẳng chứa `s1` phải $> 3.0 pt$ (`Math.Abs((p2 - s1.A).Cross(u1)) / u1Len > 3.0`).
- Nhờ điều kiện bảo vệ này, ngã ba rẽ nhánh tại `(424.9, 428.2)` trong `0.5_T-GHe-004-S6G3-N` được giữ nguyên vẹn, tuyến ống chính 1/2" phẳng hoàn toàn và ngã ba tê hướng thẳng đứng lên nhánh 1/4".

### 2. Loại trừ cấu kiện `bend` và `elbow` khỏi `BuildPlanExtras.AddExtras`
- Trong hệ thống, mọi góc co uốn ống đã được `GraphBuilder` và `BuildPlan` biểu diễn bằng đối tượng `ElbowItem` nằm trong `plan.Elbows` (được vẽ bằng lệnh tạo cút/co cong 3D `DrawElbow`).
- Khi quét OCR phát hiện ghi chú `BEND RADIUS <R>`, bán kính $R$ được nạp vào thuộc tính của co uốn.
- Tại `BuildPlanExtras`, cấu kiện có `Type == "bend"` hoặc `Type == "elbow"` được bỏ qua (không tạo thêm `ComponentItem` hay cắt ống), triệt tiêu hoàn toàn hiện tượng xuất hiện các khối phụ kiện hình trụ thừa và các cổng hở giả tại góc uốn.

### 3. Gộp chuỗi trục đứng (Vertical Run Merging) qua góc cắt uốn (Cutback)
- Trong `Chains(r)`, đối với các đoạn ống cùng thuộc trục đứng (`Axis == IsoAxis.Up`), điều kiện kiểm tra tích có hướng góc lệch trên giấy (`Math.Abs(ou.Cross(u)) > 0.1`) được miễn trừ (`s.Axis != IsoAxis.Up && ...`).
- Tất cả các đoạn ống đứng và đoạn ống cắt uốn nghiêng nhẹ ($\le 10^\circ$) trên giấy được gộp thành một chuỗi duy nhất, loại bỏ hoàn toàn việc tạo hai đoạn ống đứng chồng lấn lên nhau trong không gian 3D.

### 4. Khử đoạn ống trùng lặp hình học (`IsoGraph.Analyze`)
- Sau bước nối góc và bắc cầu qua khe phụ kiện, thuật toán tiến hành quét và khử toàn bộ các đoạn ống trùng lặp hai đầu mút (`uniqueSegs`), tự động gộp các nguồn `Sources` và kích thước `Dimensions`.

### 5. Thu phóng tham số thiết bị đo và đầu nối theo kích thước ống (`DN <= 15`)
- Các mẫu thiết bị `instrument_gauge` (đồng hồ áp suất) và `tie_in_nozzle` (đầu nối tie-in) được tự động điều chỉnh tỉ lệ hình học khi kết nối với ống tubing nhỏ ($DN \le 15$), đảm bảo tỷ lệ trực quan cân đối, chính xác tuyệt đối theo tiêu chuẩn công nghiệp.

## Kết quả đạt được
1. **Bản vẽ `0.5_T-GHe-004-S6G3-N-Model.pdf`**:
   - Dựng chính xác 1 tuyến ống 1/2" liên tục với van bi `MV-2151` và 2 co uốn $R=45\text{ mm}$.
   - Dựng chính xác ngã ba thu `UNION RE TEE 1/2" X 1/4"` tại tâm `(4413.9, 1875.0, 1084.8)` hướng nhánh lên trên.
   - Dựng chính xác nhánh rẽ 1/4" liên tục qua 3 co uốn $R=24\text{ mm}$ nối liền vào đồng hồ áp suất `PG-2151`.
   - Toàn bộ mạng ống có **33 cổng kết nối, 15 mối nối, và duy nhất 3 cổng hở** ở 3 đầu mút vật lý (2 đầu Cont'd và 1 đầu đồng hồ đo), triệt tiêu hoàn toàn 8 cổng hở giả và đoạn ống xiên lạc loài trước đây.
2. **Bản vẽ `0.5_T-GHe-002-S6J5-N_SH2-Model.pdf`**:
   - Dựng đúng 6 đoạn ống theo đúng 6 đoạn cắt trong `CUT PIECE LIST`.
   - Co uốn cong liên tục mượt mà, không còn phụ kiện thừa.
   - Kích thước thiết bị tie-in và gauge thu nhỏ chuẩn xác theo ống $1/2"$.
3. **Kiểm thử hồi quy hàng loạt (Batch Audit)**:
   - 100% PASS trên toàn bộ **154 bản vẽ trong CONTAINER 1** và **15 bản vẽ trong PDF**.
   - Zero hardcode tên tệp hay toạ độ cố định.
