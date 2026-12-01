# ADR-0032: Hybrid Neuro-Symbolic Architecture for Isometric Symbol Recognition (Kiến trúc Lai Neuro-Symbolic trong Nhận dạng Ký hiệu Isometric)

## Bối cảnh và Thách thức

Trong các bản vẽ Isometric đường ống thực tế (như các bản in từ ISOGEN, CADMATIC, SmartPlant):
1. **Lỗi ngộ nhận ký hiệu (Symbol Misclassification)**:
   - Các linh kiện nằm tại khe hở đồ họa (`Bridged` segment) trước đây bị hệ thống gán cứng mặc định là `"valve"` nếu hai phân đoạn nối chưa được gán sẵn hai cỡ đường kính khác nhau (`segA.Dn != segB.Dn`).
   - Tại vị trí Côn thu (Reducer) ở phân đoạn nối giữa Tê và Co trên file mẫu `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`, bản vẽ chỉ có nhãn cỡ chung của tuyến là $DN15$ ($1/2"$), khiến điều kiện `segA.Dn != segB.Dn` bị đánh giá sai và hệ thống tự động sinh ra một Van bích có tay quay màu đỏ thay vì Côn thu.
   - Tương tự, tại các đầu hở cuối tuyến (`DetectTerminalFittings`), code cũ đếm số nét vẽ $\ge 4$ rồi mặc định gán là `"valve"`.
2. **Hạn chế của phương pháp trích xuất văn bản truyền thống (`pdf-inspector`)**:
   - Thư viện như `firecrawl/pdf-inspector` được thiết kế cho hệ thống RAG văn bản, hoàn toàn không hỗ trợ đồ họa vector kỹ thuật, không hiểu hình chiếu trục đo isometric ($30^\circ/90^\circ/150^\circ$), và không đọc được các bản vẽ mà toàn bộ chữ bên trong viewport đã bị phân rã thành các nét vẽ path (font SHX).
3. **Sự bùng nổ độ phức tạp khi viết code hình học thủ công (Heuristic Code Bloat)**:
   - Việc viết hàng nghìn dòng code quy tắc hình học cho từng loại ký hiệu phụ kiện rất dễ gãy vỡ khi gặp các quy ước vẽ khác nhau của từng phần mềm thiết kế và draftsman.

---

## Quyết định Thiết kế: Kiến trúc Lai Neuro-Symbolic (Hybrid Neuro-Symbolic Architecture)

Để giải quyết triệt để vấn đề nhận dạng ký hiệu mà không làm phình to mã nguồn quy tắc và không gây ảo giác tọa độ CAD, chúng tôi quyết định chuẩn hóa mô hình hai trụ cột:

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                       HYBRID NEURO-SYMBOLIC PIPELINE                        │
├──────────────────────────────────────┬──────────────────────────────────────┤
│    DETERMINISTIC VECTOR ENGINE (C#)  │     AGENT VISION & SEMANTICS (AI)    │
│  - Snap tọa độ milimét chính xác     │  - Nhận diện ngữ nghĩa thị giác      │
│  - Truy vết tim tuyến & cao độ Z     │  - Đọc chữ stroke/SHX trong viewport │
│  - Cắt ống, ráp Solid3d chuẩn Brep   │  - Phân loại ký hiệu phức tạp        │
│  - Bền vững nón cụt ACIS             │  - Giám sát & phê duyệt chủng loại   │
├──────────────────────────────────────┴──────────────────────────────────────┤
│             OFFLINE FALLBACK: GEOMETRIC SYMBOL CLASSIFIER                   │
│  - Trapezoid (2 đáy song song, tỷ lệ >= 1.35) ───► Concentric Reducer       │
│  - Bowtie (hai tam giác đối đỉnh / tay quay)  ───► Flanged Valve            │
│  - Parallel lines (cặp nét song song hẹp)     ───► Flange                   │
└─────────────────────────────────────────────────────────────────────────────┘
```

### 1. Phân định rõ trách nhiệm giữa C# và Agent
- **Động cơ Tất định (Deterministic Vector Engine - C#)**:
  - Giữ quyền kiểm soát 100% việc tính toán tọa độ không gian milimét $(X, Y, Z)$, góc xoay ma trận 3D, bẻ góc co, phân nhánh tê, và thực hiện các phép toán Boolean `Solid3d` (Unite/Subtract) trong AutoCAD.
  - Tuyệt đối không để Agent tự phát sinh tọa độ milimét số học thô (tránh spatial hallucination).
- **Agent Phân loại Ký hiệu (Agent Symbol Classifier - VLM / LLM)**:
  - Khi gặp cụm ký hiệu hoặc khe hở linh kiện (`Bridged` segment, `OpenEnd`), hệ thống trích xuất ảnh cắt cục bộ ($200 \times 200\text{ px}$) hoặc bản tóm tắt vector cục bộ để Agent Vision phân loại chính xác chủng loại (`reducer`, `valve_gate`, `valve_globe`, `valve_check`, `flange`, `y_strainer`, `olet`...).
  - Đọc nhãn cỡ phụ ghi bằng nét vẽ SHX kề bên ký hiệu (ví dụ: `RED 3/4x1/2`).

### 2. Bộ phân loại hình học đa giác ngoại tuyến (GeometricSymbolClassifier)
- Cung cấp cơ chế phân loại hình học độc lập, chạy tức thời với độ trễ 0ms khi không có kết nối Agent hoặc người dùng ở chế độ Offline:
  - **Nhận diện Côn thu (Trapezoid Reducer Classifier)**: Quét các nét vẽ ngang (transverse lines, góc nghiêng so với trục ống $\approx 60^\circ/90^\circ/120^\circ$). Nếu tồn tại cặp nét song song có độ dài chênh lệch với tỷ lệ $L_{\max} / L_{\min} \ge 1.35$ cách nhau một khoảng dọc trục ống $\to$ Nhận diện là Côn thu đồng tâm (`reducer`).
  - **Xác định chiều thu phóng (Taper Direction)**: So sánh khoảng cách từ đáy lớn/đáy nhỏ tới các đầu mút phân đoạn ống để xác định chiều `A_to_B` hoặc `B_to_A`.
  - **Kế thừa và lan truyền đường kính**: Khi bản vẽ chỉ có cỡ danh định chung $DN_{\text{line}}$, đầu lớn mang $DN_{\text{large}} = DN_{\text{line}}$, đầu nhỏ suy diễn theo cấp tiêu chuẩn liền kề $DN_{\text{small}} = \text{NextStandardSizeDown}(DN_{\text{large}})$, đồng thời tự động cập nhật cỡ của nhánh ống phía sau côn thu thành $DN_{\text{small}}$.

### 3. Cấu trúc mô-đun hóa `ISymbolClassifier`
- Định nghĩa giao diện `ISymbolClassifier` trong `PipingAgent.Iso`:
  - `GeometricSymbolClassifier`: Xử lý phân loại hình học hoàn toàn cục bộ.
  - `HybridSymbolClassifier`: Tích hợp bộ kết nối `ILlmProvider` của Agent, thử nghiệm phân loại qua Agent khi có mạng và tự động chuyển về `GeometricSymbolClassifier` khi offline hoặc lỗi.
- Đưa `ISymbolClassifier? SymbolClassifier` vào `IsoOptions`, cho phép cấu hình linh hoạt từ AutoCAD, Build Studio hoặc bài kiểm thử.

---

## Các lựa chọn đã bị bác bỏ

1. **Bác bỏ việc sử dụng `firecrawl/pdf-inspector`**:
   - Thư viện này chỉ phục vụ phân loại trang và trích xuất text/markdown cho RAG; hoàn toàn không có khả năng đọc vector CAD, không có khái niệm hình chiếu trục đo isometric và không hỗ trợ tái tạo mô hình kỹ thuật.
2. **Bác bỏ việc giao toàn bộ bài toán CAD 3D cho Agent Vision (Pure Agent CAD Generation)**:
   - Các mô hình thị giác ngôn ngữ hiện nay không thể suy đoán tọa độ 3D chính xác tới milimét, dẫn tới các khớp nối ống bị lệch tâm, hở cổng và đứt gãy tuyến.
3. **Bác bỏ việc duy trì gán mặc định Van cho mọi khe hở đồ họa**:
   - Gây sai lệch nghiêm trọng giữa bản vẽ thiết kế 2D và mô hình 3D thực tế xuất ra trong AutoCAD (như lỗi nhận nhầm Côn thu thành Van có tay quay).
