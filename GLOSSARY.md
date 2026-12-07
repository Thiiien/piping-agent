# Piping Domain Glossary

Ngôn ngữ chuẩn (ubiquitous language) cho hệ thống nhận diện mô hình đường ống (Piping Model Reconstruction), thống nhất thuật ngữ giữa bình đồ 2D (Piping Layout) và bản vẽ đẳng cự (Isometric/ISOGEN).

## Core Domain

**Piping Model**:
Mô hình dữ liệu trung gian biểu diễn toàn bộ mạng lưới đường ống, phụ kiện, kết cấu và thiết bị được trích xuất từ bản vẽ.
_Avoid_: 3D Model, CAD Entity, Piping IR

**Line**:
Tập hợp các đoạn ống và phụ kiện cùng mang một số hiệu đường ống (Line Number) và quy cách kỹ thuật (Piping Spec).
_Avoid_: Pipeline, Tuyến ống

**Run**:
Đoạn liên tục trên một Line chạy giữa hai điểm nối nhánh hoặc hai điểm kết nối thiết bị.
_Avoid_: Pipe branch, Nhánh ống

**Segment**:
Một đoạn ống thẳng đơn lẻ nối giữa hai điểm mút hoặc hai phụ kiện liên tiếp.
_Avoid_: Pipe, Ống con, Vector

**Node**:
Điểm kết nối không gian giữa các đoạn ống, phụ kiện hoặc điểm rẽ nhánh.
_Avoid_: Point, Vertex, Vertex3D

**Component**:
Phụ kiện đường ống lắp trên tuyến như cút, tê, van, côn thu hoặc mặt bích.
_Avoid_: Fitting, Accessory, Phụ tùng

**Equipment**:
Thiết bị công nghệ (bồn bể, máy bơm, tháp) kết nối với hệ thống đường ống thông qua các đầu vòi (nozzle).
_Avoid_: Vessel, Pump, Khối thiết bị

**Structure**:
Kết cấu xây dựng hỗ trợ đường ống như giá đỡ (pipe rack), dầm thép hoặc cột bê tông.
_Avoid_: Civil, Steel frame, Giàn đỡ

**Port**:
Cổng kết nối vật lý trên một phụ kiện hoặc vòi thiết bị xác định vị trí, hướng và đường kính danh định nối với ống.
_Avoid_: Connection point, Joint, Điểm đầu

**Provenance**:
Thông tin nguồn gốc liên kết một đối tượng trong mô hình với thực thể đồ họa gốc trên bản vẽ nguồn.
_Avoid_: Source trace, Audit log

## Isometric Domain

**Isometric Drawing**:
Bản vẽ đơn tuyến chiếu trục đo biểu diễn hình học 3D của một tuyến ống độc lập dùng cho chế tạo và lắp đặt.
_Avoid_: 3D Drawing, Iso sheet, Bản vẽ chế tạo

**ISOGEN**:
Định dạng xuất bản vẽ isometric tự động chuẩn công nghiệp (tạo ra các lớp PIPE, DIMLINES, MATLIST, ISOTEXT).
_Avoid_: AutoIso, Iso generator

**Anchor**:
Điểm mốc tọa độ 3D xác định rõ ràng trên bản vẽ (như vòi thiết bị hoặc mặt bích) dùng để cố định hệ tọa độ tuyệt đối.
_Avoid_: Neo, Fixed point, Datum point

**Span**:
Khoảng cách đo gióng giữa hai điểm mốc hoặc phụ kiện trên trục đo kèm theo con số kích thước tương ứng.
_Avoid_: Đoạn gióng, Dimension span

**Bridged Segment**:
Đoạn ống đồ họa bị ngắt quãng trên bản vẽ (như bị chèn phụ kiện hoặc nét khuất) nhưng thuộc về cùng một đoạn ống liên tục.
_Avoid_: Broken line, Nối khe

**Callout**:
Ký hiệu quả bóng hoặc ô số thứ tự trên bản vẽ chỉ đến một phụ kiện để tra cứu bảng vật tư.
_Avoid_: Ô số, Balloon, Part tag

**MATLIST**:
Bảng liệt kê danh mục vật tư thiết bị (Bill of Materials) trên bản vẽ isometric.
_Avoid_: BOM, Bảng vật tư, Part list

**Cut Piece List**:
Bảng kê chiều dài thực tế cần cắt cho từng đoạn ống thẳng sau khi đã trừ độ chiếm chỗ của phụ kiện.
_Avoid_: Cut pipe, Bảng cắt ống

**Continuation**:
Ký hiệu mũi tên hoặc ghi chú tham chiếu chuyển tiếp giữa các tờ bản vẽ khác nhau của cùng một tuyến ống.
_Avoid_: See iso, Điểm nối tờ, Next sheet

## 2D Layout Domain

**Piping Layout**:
Bản vẽ bình đồ mặt bằng biểu diễn hướng tuyến, cao độ và vị trí lắp đặt đường ống trong không gian nhà xưởng.
_Avoid_: 2D Plant, Mặt bằng đường ống

**Centerline**:
Đường tim ống đơn hoặc đôi biểu diễn tim hình học của tuyến ống trên bình đồ.
_Avoid_: Trục ống, Tim tuyến

**BOP (Bottom of Pipe)**:
Cao độ đo tới đáy ngoài của ống, dùng để tính toán điểm kê lên giá đỡ.
_Avoid_: Đáy ống, Elevation bottom

**TOP (Top of Pipe)**:
Cao độ đo tới đỉnh ngoài của ống.
_Avoid_: Đỉnh ống, Elevation top

**TOS (Top of Steel)**:
Cao độ mặt trên của dầm thép đỡ ống.
_Avoid_: Mặt dầm, Đỉnh thép

**Elevation Datum**:
Mốc cao độ chuẩn của dự án để quy đổi các giá trị cao độ tương đối (+EL, EL).
_Avoid_: Mốc 0, Datum plane

## Agent & Configuration Domain

**Convention Profile**:
Bộ quy ước khai báo ánh xạ các lớp, block, kiểu chữ và tiêu chuẩn đường ống tương ứng với phong cách vẽ của dự án.
_Avoid_: Config, Setup file, Hồ sơ nhận diện

**Draft Profile**:
Hồ sơ quy ước tạm thời do trợ lý AI khảo sát và đề xuất trong bộ nhớ phiên làm việc trước khi được kỹ sư phê duyệt.
_Avoid_: Temp profile, Đề xuất nháp

**Agent**:
Trợ lý AI vận hành độc lập với CAD qua mô hình ngôn ngữ lớn để khảo sát bản vẽ, đề xuất hồ sơ và gợi ý giải quyết các điểm mơ hồ.
_Avoid_: Bot, Copilot, Plugin AI

**Hermes Proxy**:
Dịch vụ cổng chuyển tiếp cục bộ tương thích giao thức OpenAI chạy ngầm trên máy trạm, tự động chèn xác thực và chuyển tiếp yêu cầu đến các nhà cung cấp mô hình.
_Avoid_: Local Server, AI Gateway, Cổng API

**Hermes Agent**:
Trợ lý AI dòng lệnh hoặc giao diện người dùng độc lập chạy trên máy trạm, có khả năng kết nối tới các máy chủ MCP để gọi công cụ ngoại vi.
_Avoid_: Bot ngoài, Hermes Client

**MCP Server (Máy chủ MCP)**:
Tiến trình dịch vụ cục bộ cung cấp các công cụ trích xuất và phân tích bản vẽ đường ống theo chuẩn Model Context Protocol cho các ứng dụng AI bên ngoài qua kênh stdio.
_Avoid_: AI Plugin, External API, Agent Bridge

**Live CAD Bridge (Cầu nối CAD Trực tiếp)**:
Kênh giao tiếp liên tiến trình (Named Pipe) giữa AutoCAD plug-in và MCP Server, cho phép AI bên ngoài truy vấn trực tiếp bản vẽ đang mở theo thời gian thực mà không cần ghi tệp ra đĩa.
_Avoid_: Direct CAD Link, Memory Hook, CAD IPC

**In-CAD MCP Client (Bộ máy khách MCP trong CAD)**:
Tính năng của cửa sổ PA_ASK cho phép giao diện hội thoại nổi trong AutoCAD trực tiếp nạp, điều phối và thực thi các công cụ theo chuẩn Model Context Protocol kết nối với mô hình ngôn ngữ lớn.
_Avoid_: CAD MCP, Chat Tooling

**Model Provider**:
Cơ chế bộ kết nối trích xuất và điều hướng yêu cầu tới mô hình ngôn ngữ lớn (OpenAI, Hermes proxy hoặc mô hình nội bộ).
_Avoid_: LLM Driver, Đầu mối kết nối

**Transient Capacity Error (Lỗi Nghẽn Tải Thượng Nguồn)**:
Trạng thái máy chủ thượng nguồn (upstream LLM provider) tạm thời quá tải lưu lượng tại giờ cao điểm và trả về mã HTTP 429, không phải lỗi hết hạn ngạch tài khoản hay sai khóa API.
_Avoid_: Quota Exceeded, Account Expired, Dead Model

**Exponential Backoff Retry (Thử Lại Lùi Thời Gian Tăng Dần)**:
Cơ chế tự động gửi lại yêu cầu API sau các khoảng thời gian chờ tăng dần (2s, 4s, 8s) khi gặp lỗi nghẽn tải tạm thời, giúp cuộc trò chuyện không bị ngắt quãng đột ngột.
_Avoid_: Instant Retry, Loop Retry, Blind Retry

**Action Tool (Công cụ Hành động)**:
Công cụ ở cấp độ quyền `ToolTier.Action` cho phép Agent thực hiện các can thiệp thay đổi hình học hoặc dữ liệu trực tiếp lên bản vẽ AutoCAD sau khi được kỹ sư phê duyệt.
_Avoid_: Direct Editor, Write Tool, Mutation Script

**Mutation Proposal (Đề xuất Can thiệp)**:
Bản mô tả có cấu trúc gồm danh sách các thao tác thêm mới hoặc sửa đổi CAD dự kiến do Agent tạo ra và lưu trong bộ nhớ tạm (Staging) để kỹ sư xem trước và phê duyệt trước khi commit.
_Avoid_: Change Request, Pending Edit, Draft Patch

**Atomic Undo Transaction (Giao dịch Hoàn tác Đơn lẻ)**:
Khối giao dịch duy nhất trong AutoCAD bọc toàn bộ các thao tác can thiệp của một đề xuất đã duyệt, cho phép kỹ sư hoàn nguyên 100% bản vẽ chỉ bằng một lệnh `UNDO`.
_Avoid_: Batch Transaction, Single Rollback, Group Undo

**Soft Delete (Xóa Mềm / Cách ly Đối tượng)**:
Kỹ thuật không xóa vật lý (Hard Delete) thực thể nguồn khỏi cơ sở dữ liệu CAD mà chỉ chuyển sang layer ẩn hoặc gán trạng thái miễn trừ, bảo toàn tính toàn vẹn nguồn gốc (Provenance).
_Avoid_: Erase Entity, Hard Delete, Xóa vĩnh viễn

**Smart Defaults (Giá trị Mặc định Thông minh)**:
Nguyên tắc ứng xử của Agent: khi người dùng yêu cầu vẽ một cấu kiện nhưng thiếu thông số phụ (tọa độ, DN, tiêu chuẩn), Agent không hỏi dồn dập mà tự áp dụng các thông số chuẩn kỹ thuật (DN100, Sch 40, tâm khung nhìn) và lập đề xuất để kỹ sư duyệt nhanh.
_Avoid_: Interrogation, Hỏi dồn, Blocking Questions

**Pipe Geometry Mutation (Thao tác Sinh Ống Mẫu)**:
Thao tác can thiệp bản vẽ ở cấp độ Action tạo đường ống 2D (đường tim Line kèm nhãn) hoặc khối 3D ACIS (theo danh mục ASME B36.10) tại vị trí chỉ định.
_Avoid_: Freehand Drawing, Vẽ tùy tiện, Raw CAD Line

**Verification Hierarchy (Hệ thống Kiểm định 4 Cấp độ)**:
Khung đánh giá độ tin cậy của can thiệp CAD: L1 (API Success - transaction không ném ngoại lệ), L2 (Entity Count Audit - số lượng thực thể tăng/giảm chính xác), L3 (Property & Geometry Audit - đối tượng đúng layer, kích thước chiều dài đạt dung sai < 0.1mm, text khớp nội dung), L4 (Visual QA - phản hồi trực quan trên màn hình).
_Avoid_: Trust-all, Blind Commit, Không kiểm định

**Post-Mutation Audit (Kiểm toán Hậu can thiệp)**:
Cơ chế tự động rà soát lại toàn bộ thực thể mới tạo hoặc sửa đổi ngay sau khi transaction hoàn tất, xuất báo cáo chỉ số định lượng (L2/L3) xác nhận bản vẽ đã được cập nhật chính xác.
_Avoid_: No-op check, Bỏ qua hậu kiểm

**Environment Guardrail (Vệ sĩ Môi trường CAD)**:
Phòng tuyến kỹ thuật bảo vệ giao dịch CAD đảm bảo mọi tính toán hình học được thực thi độc lập với trạng thái tạm thời của người dùng như chế độ bắt điểm chuột (OSNAP) hay biến hệ thống hiển thị.
_Avoid_: Mouse click simulator, Snap dependency

**WCS Enforcement (Ép buộc Tọa độ Thế giới)**:
Nguyên tắc chuẩn hóa bắt buộc mọi tọa độ điểm chèn và vector định hướng phải được tính theo Hệ tọa độ thế giới (World Coordinate System), loại bỏ nguy cơ lệch tọa độ khi bản vẽ đang xoay trục người dùng (UCS).
_Avoid_: UCS assumption, Local coordinate leak

**Document Target Binding (Khóa liên kết Tài liệu)**:
Cơ chế gắn chặt mỗi đề xuất can thiệp (Mutation Proposal) với đường dẫn hoặc định danh của bản vẽ đích, ngăn chặn việc commit nhầm thay đổi vào tab bản vẽ khác khi kỹ sư chuyển đổi tài liệu trong AutoCAD.
_Avoid_: Unbound Mutation, Loose Target, Tráo tab bản vẽ

**Mutation Evidence (Bằng chứng Thực thi Can thiệp)**:
Bản ghi bằng chứng vật lý sinh ra sau khi commit thành công gồm danh sách Handle, tọa độ hộp bao (BoundingBox), số liệu đo đạc thực tế và tem thời gian, hiện thực hóa triết lý "Tool success is not task success".
_Avoid_: Empty Success, Unverified Result, Không bằng chứng

**CAD Health Doctor (Bác sĩ Chẩn đoán Hệ thống CAD)**:
Công cụ tự chẩn đoán toàn diện (qua lệnh PA_DOCTOR hoặc tool cad_doctor) kiểm tra tính sẵn sàng của bản vẽ, proxy AI, thư viện ASME Catalog và quyền can thiệp mà không làm gián đoạn hay sửa đổi bản vẽ.
_Avoid_: Blind Debug, Phỏng đoán lỗi

**Delivery Freshness Gate (Cổng kiểm soát Độ mới Bàn giao)**:
Nguyên tắc kiểm tra đảm bảo mọi dữ liệu bàn giao (bản vẽ, báo cáo, hồ sơ quy ước) phải được sinh mới hoặc cập nhật từ chính phiên làm việc hiện tại, loại bỏ nguy cơ đọc nhầm tệp rác cũ còn sót lại.
_Avoid_: Stale Delivery, Tệp cũ còn sót

**Direct CAD Execution (Thực thi Trực tiếp Can thiệp CAD)**:
Phương thức cho phép Agent tự động commit ngay lập tức thay đổi vào AutoCAD (qua cờ auto_apply) trong một bước duy nhất khi kỹ sư ra lệnh vẽ hoặc sửa đổi trực tiếp, loại bỏ hoàn toàn ma sát phải copy-paste mã đề xuất qua lại.
_Avoid_: Multi-step friction, Bắt buộc duyệt thủ công

**Native Undo Safety (An toàn Hoàn tác Gốc)**:
Cơ chế bảo vệ dựa trên giao dịch nguyên tử của AutoCAD, cho phép kỹ sư hoàn tác 100% mọi thao tác vẽ/chỉnh sửa của Agent tức thì bằng phím tắt Ctrl+Z hoặc lệnh U/UNDO mà không làm hỏng dữ liệu gốc.
_Avoid_: Destructive Write, Không thể hoàn tác

**Resilient Proposal Resolution (Phân giải Đề xuất Dung sai)**:
Cơ chế tìm kiếm và suy diễn thông minh cho phép hệ thống tự động nhận diện đúng đề xuất can thiệp ngay cả khi người dùng gõ sai tiền tố (ví dụ pro- thay vì prop-) hoặc tự động chọn đề xuất duy nhất đang chờ khi người dùng không truyền proposal_id.
_Avoid_: Strict Hash Match, Lỗi từ chối do chính tả

## UI & Interaction Domain

**Modeless Chat Window (Cửa sổ Nổi Trò chuyện)**:
Cửa sổ giao diện hội thoại AI độc lập, hiển thị nổi trên AutoCAD (modeless), không khóa chuột hay bàn phím, cho phép kỹ sư vừa pan, zoom, kiểm tra bản vẽ vừa tương tác trực tiếp với Agent.
_Avoid_: Modal Dialog, Cửa sổ chặn, Popup cứng

**PaletteSet (Bảng điều khiển neo)**:
Bảng giao diện mặc định có thể neo vào mép màn hình (dockable panel) của AutoCAD, chuyên dùng để hiển thị và tra cứu các bảng dữ liệu kỹ thuật nhiều thẻ (Tổng quan, Vấn đề, Tuyến ống, Đoạn chạy, Hồ sơ, Nhật ký).
_Avoid_: Sidebar, Menu phụ, Khung nổi

**Scope Boundary (Ranh Giới Phân Chia Phạm Vi Công Việc)**:
Ranh giới chuyển giao hoặc giao diện kỹ thuật giữa các bên (Battery Limit, Interface Boundary) trên bản vẽ thiết kế đường ống công nghiệp, được ghi chú bằng các cụm từ như `SCOPE: BY CUS`, `SCOPE: BY DIG`, `SCOPE: BY OTHERS`. Tuyến ống của bản vẽ hiện tại kết thúc tại mặt bích hoặc mối nối này; toạ độ neo ghi kèm theo chỉ dẫn `SEE ISO ...` thuộc về bản vẽ của nhà thầu bên ngoài tiếp nối và không được dùng để cưỡng bức bóp méo hình học ống của bản vẽ hiện tại.
_Avoid_: Gán sai toạ độ ngoài phạm vi thành điểm đóng tuyến, Co kéo ống để chạm neo của bản vẽ khác.

**False Equipment Elimination (Khử Thiết Bị Giả Trên Isometric Spool)**:
Bản vẽ bố trí tổng thể mặt bằng (Piping Layout / Plot Plan) và bản vẽ chế tạo gia công ống đẳng cự (Isometric Spool) có bản chất khác nhau. Trên bản vẽ Isometric Spool, các vòng tròn thẻ thiết bị đo lường (như `PG-2102`, `PT-0505`) hoặc điểm đấu nối bồn là các nhãn thông tin kỹ thuật được ghi vào ghi chú metadata, không cấu thành các khối hình học thiết bị (Equipment solids) chèn đè vào mô hình 3D ống.
_Avoid_: Bịa khối trụ thiết bị (equipment cylinder) từ thẻ đồng hồ đo áp trên bản vẽ isometric.

**Tangential Bend Continuity (Tính Liền Mạch Tiếp Tuyến Co/Uốn)**:
Quy chuẩn hình học bắt buộc trong dựng hình 3D đường ống, trong đó điểm đầu và điểm cuối của cung uốn (bend) hoặc phụ kiện co (elbow) phải trùng khít hoàn toàn về toạ độ và tiếp tuyến với miệng đoạn ống thẳng nối tiếp, triệt tiêu mọi khe hở rời rạc (cổng hở trung gian) và góc xoay phi vật lý.
_Avoid_: Co rời, Cổng hở trung gian, Lệch góc tiếp tuyến.

**Hybrid PDF Ingestion (Bộ Nạp PDF Lai Ghép)**:
Cơ chế phân loại và đọc tài liệu PDF kỹ thuật hai tầng: Tầng 1 kiểm tra trực tiếp luồng PDF qua `PdfPig` (`IsoPdfReader.ShouldAutoOcr`) để phát hiện nhanh tài liệu chứa lớp văn bản số đủ điều kiện hay bản vẽ SHX/quét raster. Nếu chứa văn bản số chuẩn, trích xuất tọa độ và bảng trực tiếp; nếu là nét chữ SHX nổ nét hoặc bản quét raster, tự động chuyển sang RapidOCR (`pdf_ocr.py`) và phân tích nét hình học.
_Avoid_: Ép buộc OCR mù quáng cho mọi tệp, Bỏ sót nét chữ SHX dạng vector, Firecrawl `pdf-inspector`.

**BOM-Constrained Component Reconciliation (Đối Chiếu Khớp Nối Cấu Kiện Theo BOM)**:
Quy trình nhận diện và định vị cấu kiện đường ống (van, phụ kiện nối, côn thu, nút bịt) bằng cách giao thoa giữa ký hiệu hình học đồ hoạ trên tuyến ống với danh mục vật tư BOM đã được bóc tách. Mỗi cấu kiện trên tuyến phải khớp với một mục vật tư trong BOM về chủng loại, kích thước danh định và chiều dài lắp đặt (face-to-face), đảm bảo mô hình 3D có đầy đủ phụ kiện thay vì chỉ là đường ống trơn.
_Avoid_: Dựng ống thẳng đè qua vị trí van, Bỏ sót phụ kiện có trong BOM.

**Parametric Instrument (Khí Cụ Đo Lường Tham Số)**:
Thiết bị đo đạc và kiểm soát lắp đặt trên đường ống (như đồng hồ áp suất, cảm biến nhiệt độ) có hình thái 3D chuyên biệt gồm chân ren kết nối, cổ đứng và mặt hiển thị đồng hồ, phân tách hoàn toàn về lớp hiển thị và màu sắc kỹ thuật với van hay phụ kiện hàn nhánh.
_Avoid_: Olet khối trụ đỏ, Van giả khí cụ.

**Tangent-to-Branch Fitting Makeup (Khớp Nối Tiếp Tuyến Co - Nhánh Tê)**:
Cơ chế tự động hiệu chỉnh khoảng cách chiếm chỗ giữa nhánh rẽ của tê và miệng tiếp tuyến của co nối sát nhau khi chiều dài hình học nhỏ hơn tổng kích thước phụ kiện danh định, bảo đảm hai phụ kiện tiếp xúc khít mặt mà không sinh đoạn ống thừa hoặc khe hở ngược.
_Avoid_: Quá dài nhánh tê, Đâm xuyên phụ kiện, Cổng hở giả.

**Port Marker Layer (Lớp Đánh Dấu Cổng Kết Nối)**:
Lớp CAD tách biệt dùng để chứa các ký hiệu hình học hiển thị trạng thái cổng kết nối (cổng hở và cổng đã nối), cho phép bật/tắt độc lập để phục vụ kiểm định topology mà không làm rối tầm nhìn mô hình 3D hoàn thiện.
_Avoid_: Vẽ vòng tròn cổng đè cố định lên layer ống chính.

**End Connection Type (Kiểu Kết Nối Đầu Cấu Kiện)**:
Hình thức đấu nối cơ khí ở hai đầu van hoặc phụ kiện (như mặt bích `flanged`, nối ren `threaded`, hàn lồng `socket_weld`, hay nối hạt bắp `compression`), quyết định việc có dựng đĩa mặt bích rộng hay dùng thân nối ren/rắc-co gọn tương xứng với cỡ ống.
_Avoid_: Mặc định dựng van mặt bích cho ống nối ren hoặc ống tubing cỡ nhỏ.

**Proportional Component Sizing (Kích Thước Cấu Kiện Tỷ Lệ Vật Lý)**:
Nguyên tắc quy đổi và kiểm định kích thước hình học 3D của cấu kiện sao cho đường kính bao, chiều dài mặt đối mặt và kích thước cơ cấu vận hành (tay gạt, vô lăng) luôn tỷ lệ thuận với đường kính ngoài (`OD`) thực tế của chính cấu kiện đó khi tra danh mục hoặc tính dự phòng.
_Avoid_: Áp đặt ngưỡng tối thiểu cố định hay dùng chung mã part number nhỏ/lớn cho mọi cỡ ống.

**Symmetric Elbow Tangent Alignment (Khớp Tiếp Tuyến Co Đối Xứng)**:
Nguyên tắc dựng co góc nối bất kỳ (`90°`, `135°`, uốn góc tùy ý) với hai cánh tiếp tuyến đối xứng bằng đúng giá trị cắt hiệu dụng nhỏ hơn (`tAvg = min(t1, t2)`), đồng thời kéo đầu đoạn ống bên phía có trim lớn hơn chạm khít đúng điểm tiếp tuyến `tAvg` của mặt cung co để triệt tiêu hoàn toàn khe hở 3D khi co bị co chống chồng khớp một phía.
_Avoid_: Giữ đầu ống ở khoảng cách danh định `t2` trong khi mặt cung co xoay dừng ở bán kính hiệu dụng `tAvg < t2`.

**Piping Spec (Mã quy cách kỹ thuật)**:
Mã định danh quy cách thiết kế gán cho một tuyến ống hoặc hạng mục vật tư (ví dụ `S3B1`, `S3H3`, `A1AS`), dùng làm khóa tra cứu vào tài liệu PMS ở Tầng 2.
_Avoid_: Plant 3D Spec, Spec giả, Nhầm với tiêu chuẩn kích thước (`ASME B36.10`).

**PMS (Piping Material Specification / Tài liệu Spec)**:
Tài liệu quy chuẩn dự án ánh xạ cặp khóa `[Mã Spec + Size + Loại linh kiện]` sang vật liệu chế tạo (`ASTM A312-TP304L`), độ dày/cấp áp lực (`SCH 10S`, `150 LB RF`) và tiêu chuẩn chế tạo hoặc mã hãng (`ASME B16.9`, `ASME B16.5`, `HY-LOK`); PMS không chứa kích thước hình học `mm`.
_Avoid_: Catalog kích thước, Bảng OD.

**Catalog (Danh mục Kích thước Hình học)**:
Tập bảng dữ liệu chuẩn hóa theo tiêu chuẩn chế tạo (`ASME B36.19`, `ASME B16.9`, `ASME B16.5`) hoặc catalog nhà sản xuất (`HY-LOK`), dùng để tra kích thước hình học 3D thực tế (`OD`, chiều dày thành ống, tâm-đến-đầu, mặt-đối-mặt, chiều dài thân, lục giác) từ kết quả quy chuẩn hoặc trực tiếp từ bản vẽ.
_Avoid_: PMS, Tài liệu Spec dự án.

**Catalog Standard (Tiêu chuẩn Danh mục)**:
Mã định danh tiêu chuẩn chế tạo hoặc hãng sản xuất (`ASME B36.10`, `ASME B16.5`, `ASME B16.10`, `HY-LOK`) dùng để tổ chức và tra cứu bảng kích thước `mm` trong `Catalog`, tách biệt hoàn toàn với `Piping Spec` của dự án.
_Avoid_: Pipe Spec, Spec giả, Nhầm với `Piping Spec` (`S3B1`, `S3H3`).

**Shape Recipe (Khuôn Hình học Tham số)**:
Định nghĩa hình thái 3D tham số (dưới dạng bộ dựng tích hợp hoặc công thức khối cơ bản khai báo) nhận quy cách từ `PMS` và kích thước `mm` từ `Catalog` để tạo hình học và các `Port` của một `Component`.
_Avoid_: Thư viện block tĩnh theo từng Spec, Dữ liệu kích thước `Catalog`.

**Component Block (Khối Cấu kiện Đóng gói)**:
`BlockTableRecord` chuẩn hóa tại gốc tọa độ địa phương `(0,0,0)` đóng gói hình học thống nhất của một `Component` theo chữ ký quy cách–kích thước, được tái sử dụng qua nhiều `BlockReference` kèm `AttributeReference` và `XData` định danh từng vị trí lắp đặt.
_Avoid_: `Solid3d` rời rạc trên ModelSpace, Block tọa độ thế giới trùng lặp cho từng thực thể.

**Quick Pre-Scan (Quét Nhanh Thông Số Tuyến)**:
Bước trích xuất nhẹ thông tin văn bản sẵn có trên tờ isometric ngay khi nạp tệp (số hiệu tuyến, cao độ, số hạng mục `MATLIST`, điểm `Continuation`) để hiển thị xem trước và ước lượng mà chưa cần giải hình học hay chạy OCR toàn phần.
_Avoid_: Full 3D Build preview, Blocking OCR.

**Horizontal Offset Triangle (Tam giác bù góc ngang)**:
Tam giác gạch chéo trên mặt bằng (ký hiệu `<góc>° H` và/hoặc ghi chú `CUTBACK TO ...°`) thể hiện hai thành phần dịch chuyển vuông góc `East/North` của một đoạn ống chéo không phải 45°; `IsoGraph` dùng hai cạnh tam giác để xác định đúng `SkewDir` thay vì ép về 45°, đồng thời loại hai số cạnh tam giác khỏi việc gán nhầm vào kích thước đoạn ống thẳng khác.
_Avoid_: Forced 45-degree skew clamping, Triangle leg misassignment.

**Angle Relief / Corner Valve (Van Góc Xả Áp 2 Cổng)**:
Van an toàn hoặc van điều áp dạng góc đặt tại đỉnh đổi hướng 90° giữa ống vào và ống xả vuông góc (như `PSV-3101` cỡ `3/4"x1/2"`), có hai cổng kết nối vuông góc (`INLET` và `OUTLET`) tương ứng hai cỡ danh định riêng biệt thay cho co 90° thông thường.
_Avoid_: Single-port straight relief stub, Unconnected discharge elbow.

**Branch Boss / Weld Connector (Đầu Nối Hàn Rẽ Nhánh)**:
Phụ kiện tách nhánh gắn trực tiếp lên thân ống chính tại khe hở rẽ nhánh (như `WELD CONNECTOR`, `WELDOLET`, `SOCKOLET` kèm cỡ `AxB NS`), có cổng nối thân (`HOST`) gắn lên thân ống chính và cổng nhánh (`BRANCH`) nối khớp với gốc đoạn ống nhánh, trong khi thân khối 3D của boss được dựng bám từ bề mặt ngoài ống chính (`RUNOD/2`, lún nhẹ chống hở khe cong) thay vì biến cả khối trụ đặc tại tim.
_Avoid_: Dropped disconnected small-bore branch, Centerline branch floating gap.

**Eccentric Reducer Offset / Flat Side (Dịch Tim Côn Thu Lệch Tâm)**:
Độ lệch trục thẳng đứng giữa hai đầu ống lớn và nhỏ qua côn thu lệch tâm theo ghi chú hướng phẳng đáy hoặc phẳng đỉnh (`FLAT SIDE D` / `FOB`, `FLAT SIDE U` / `FOT` kèm trị số `XXMM OFFSET` hoặc `(OD_lớn - OD_nhỏ)/2`). Đồ thị 3D bắt buộc dịch cao độ đường tâm (`Z`) ngay tại thân côn thu theo hướng lệch tương ứng để khớp cao độ `EL` thực tế của các nhánh nối tiếp thay vì giữ đồng tâm như côn đồng tâm.
_Avoid_: Concentric centerline across eccentric reducer, Post-reducer elevation mismatch.

**Font-Invariant Isometric Scanning (Quét Isometric Bất Biến Kiểu Chữ & Mẫu PDF)**:
Nguyên tắc nhận dạng bản vẽ isometric sao cho kết quả hình học và cỡ ống không phụ thuộc vào nguồn chữ (vector gốc hay SHX nổ nét), độ dày nét của trình xuất PDF, hay bố cục bảng mẫu của từng hãng: tiền xử lý OCR tự điều chỉnh theo độ mảnh nét thực tế của trang, kết hợp tầng đồ thị đối chiếu bất biến neo–đường gióng để miễn nhiễm với sai số ký tự cục bộ.
_Avoid_: Single-template OCR tuning, Font-specific dimension hack.

**Anchor-Constrained Collinear Span Distribution (Phân Bổ Chuỗi Thẳng Hàng Theo Neo)**:
Nguyên tắc phân chia một kích thước tổng dọc tuyến ống chính bị tách tại các ngã ba rẽ nhánh (`Tê`, `Olet`) về từng đoạn con theo tỷ lệ hình học ngay cả khi xuất hiện nhãn số phụ/nhiễu xen vào một đoạn hoặc khi neo tọa độ nằm gián tiếp sau một đoạn đứng `Up` (không làm đổi `E, N`), đồng thời tái phân bổ ngay khi ràng buộc neo loại bỏ số nhiễu.
_Avoid_: Header collapse on noisy sub-dimension, Anchor-bypassed tee clustering.

**Branch DN Consensus (Đồng Thuận Cỡ Danh Định Nhánh Đa Nguồn)**:
Cơ chế xác định cỡ danh định (`DN`) cho vùng ống cùng cỡ trên một nhánh rẽ bằng cách đối chiếu đồng thời ba neo vật lý: cỡ nhánh tại gốc tách (`Weld Connector` / `Olet`), cỡ kết nối thiết bị đầu cuối (`Instrument` / `Valve` / `End Fitting`), và mục cắt ống (`Cut Piece List`), dừng tại ranh giới phụ kiện đổi cỡ (`Reducer` hoặc van 2 cỡ `Dn2 != Dn`) để chống gán nhầm nhãn cỡ lân cận khi OCR đọc thiếu ký tự.
_Avoid_: Nearest-text-only DN assignment, Overwriting multi-size reducer/valve transitions.

**Pipe Support Classification (Phân Loại Gối Đỡ Ống Đẳng Cự)**:
Nhóm hạng mục giá đỡ, gối trượt, lò xo hoặc thanh treo đường ống (`Support` / thẻ `PS-xxx` khi không thuộc cụm van an toàn `PSV` trong BOM/ngữ cảnh). Trong quy trình bóc tách bản vẽ đẳng cự hiện tại, gối đỡ được phân loại và giữ ở dữ liệu kiểm kê vật tư thay vì bị nhận nhầm thành van an toàn hoặc dựng thành kết cấu thép 3D lên mô hình đường ống áp lực.
_Avoid_: Misclassifying `PS-` pipe supports as relief valves (`PSV`), Generating structural steel solids on piping spools.

**Library Layer (Tầng Thư Viện Quy Chuẩn)**:
Mức độ phạm vi và thứ tự ưu tiên nạp của dữ liệu `Catalog`, `PMS` và `Shape Recipe` theo bốn lớp từ chung đến riêng: mặc định đi kèm phần mềm (`Default`), dùng chung toàn công ty (`Company`), trạm làm việc cá nhân (`Workstation`), và thư mục cạnh bản vẽ dự án (`Project`). Dữ liệu ở tầng hẹp hơn trộn và ghi đè ở cấp từng khóa chi tiết mà không làm mất phần còn lại.
_Avoid_: Sửa trực tiếp file trong gói cài đặt, Ghi đè toàn bộ file làm mất quy chuẩn mặc định.

**Source Document (Tài Liệu Nguồn Kỹ Thuật)**:
Tệp tài liệu kỹ thuật gốc do kỹ sư đưa vào hệ thống (như `PDF`, `Excel`, `CSV`, `Markdown` tiêu chuẩn hãng hoặc đặc tả vật tư dự án `PMS`), được bóc tách và xem trước thành dữ liệu `Catalog` hoặc `PMS` chuẩn hóa (`mm`, `DN`) kèm dấu vết nguồn gốc và cờ kiểm chứng `verified` trước khi lưu vào một `Library Layer`.
_Avoid_: Nạp thô không kiểm soát vào kho dùng chung, Nhầm tệp tài liệu gốc với `Catalog`/`PMS` đã chuẩn hóa.

## P&ID Domain

**P&ID (Piping and Instrumentation Diagram)**:
Sơ đồ công nghệ và điều khiển biểu diễn kết nối logic giữa thiết bị, đường ống, van, phụ kiện đặc biệt và vòng đo lường điều khiển mà không theo tỷ lệ hình học không gian.
_Avoid_: PID, Mặt bằng đường ống, Isometric Drawing

**Legend Sheet (Trang Bảng Ký Hiệu)**:
Tờ quy ước ký hiệu chuẩn đi kèm bộ bản vẽ `P&ID` định nghĩa hình thái đồ họa của từng loại van, phụ kiện đặc biệt và khí cụ đo lường dùng trong dự án.
_Avoid_: Bìa ký hiệu, Symbol template

**MTO (Material Take-Off / Bảng Thống Kê Vật Tư P&ID)**:
Bảng tổng hợp số lượng và quy cách của các `Component` (van, phụ kiện nội tuyến) và `Instrument` được bóc tách từ một hoặc nhiều tờ `P&ID`, phân biệt với `MATLIST` vốn gắn riêng cho từng tờ chế tạo isometric.
_Avoid_: Fitting list, BOM isometric, Part count

**Spec Break (Điểm Chuyển Quy Cách)**:
Ký hiệu ranh giới trên tuyến `P&ID` đánh dấu vị trí chuyển đổi `Piping Spec` hoặc cấp áp lực (`Rating`) giữa hai đoạn ống liền kề.
_Avoid_: Line break, Đổi chuẩn ống

