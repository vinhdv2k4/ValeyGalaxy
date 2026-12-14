# Danh sách hình ảnh cần làm lại: chuyển từ pixel art sang 2D vẽ tay / vector

> Kiểm kê từ thư mục `Assets/` (khoảng 1.720 file PNG, chưa tính bản dịch đa ngôn ngữ).
> Mỗi mục ghi: **file gốc → nội dung → số lượng → kích thước đề xuất**.
> Mức ưu tiên: **P1** = bắt buộc để chơi được vòng lặp chính (nông trại, làng, mỏ, NPC, UI).
> **P2** = nội dung phụ (lễ hội, sa mạc, nội thất). **P3** = khu vực/tính năng chưa dùng hoặc tùy chọn.

---

## 0. Quy chuẩn kỹ thuật (đọc trước khi vẽ)

### 0.1 Tỉ lệ
Game hiện dùng đơn vị 16 px = 1 ô (tile), phóng ×4 khi hiển thị. Với art không pixel, đề xuất **vẽ ở 128 px/ô** (×8 so với gốc). Mức này nét trên màn hình 1080p và 1440p, và vẫn giữ được bố cục cũ.

| Loại | Gốc (px) | Đề xuất (px) |
|---|---|---|
| 1 ô đất/tile | 16×16 | 128×128 |
| Nhân vật đi lại (1 frame) | 16×32 | 128×256 |
| Chân dung hội thoại (1 biểu cảm) | 64×64 | 512×512 |
| Icon vật phẩm | 16×16 | 128×128 |
| Vật phẩm lớn (máy móc, lò...) | 16×32 | 128×256 |
| Thú nuôi nhỏ / lớn | 16×16 / 32×32 | 128×128 / 256×256 |
| Công trình | 48–112 × 64–144 | ×8 |

### 0.2 Import trong Unity
Đổi Filter Mode từ `Point` sang `Bilinear`, tắt Compression hoặc dùng High Quality, bật mipmap cho tile ở thế giới. Chỉnh `Pixels Per Unit` cho khớp (16 → 128) để kích thước thế giới không đổi.

### 0.3 Ràng buộc từ code
Nhiều hệ thống **cắt atlas theo lưới cố định**:
- `ItemData.CreateAtlasSprite`: `springobjects` 24 cột × 16 px.
- `StardewUiAtlas` / `Cursors`: hàng trăm `Rect` ghi cứng.
- `NpcSprites`: frame 16×32.
- `OnlineItemCatalog`: big craftables 8 cột × 16×32.

**Cách an toàn nhất:** giữ **nguyên bố cục atlas**, chỉ phóng ×8 rồi đổi hằng số kích thước ô trong code (một chỗ cho mỗi atlas). Nếu muốn bỏ atlas, phải chuyển dần sang `Sprite` riêng hoặc Unity Sprite Atlas, và đó là một đợt refactor riêng.

### 0.4 Nhân vật nên dùng rig Spine
Dự án đã có sẵn **Spine** (`Assets/Spine`). Với 2D không pixel, nên vẽ nhân vật theo **từng bộ phận** (đầu, thân, tay, chân, tóc, áo) rồi rig xương, thay cho việc vẽ từng frame. Cách này giảm khối lượng gấp 5–10 lần, nhất là với người chơi (tóc × áo × quần × mũ).

### 0.5 Bản quyền
Toàn bộ art, tên địa danh (*Pierre's General Store*, *Stardrop Saloon*, *Joja*...) và tilesheet hiện tại là của Stardew Valley. Làm lại art gốc là bước bắt buộc nếu muốn phát hành hoặc nộp đồ án như sản phẩm riêng. Nên đổi luôn tên địa danh cùng đợt với tên NPC.

---

## 1. Nhân vật (P1)

### 1.1 Dân làng: sprite đi lại (`Content/Characters/`)
30 dân làng: Linh, Khang, Hạnh, Thạch, Viễn, Tùng, Ngân, Bà Cúc, Ông Hòa, Phúc, Vy, Minh, Bông, Lan, Hùng, Thảo, Định, Mộc, Nga, Trâm, Loan, Hiền, Lộc, Đào, Tú, Cát, Đăng, Sơn, Bin, Hải.
- **Mỗi người:** 4 hướng × 4 frame đi + 4–8 frame hoạt động riêng (đọc sách, câu cá, rèn, ngồi...). Gốc khoảng 20 frame/người.
- **Biến thể mùa:** `_Winter` (28 người), `_Beach` (21 người), ngoài ra `Maru_Hospital`, `Sam_JojaMart`, `Shane_JojaMart`.
- **Tổng:** khoảng 30 bộ chính + 52 bộ biến thể. Nếu dùng Spine: **30 rig + skin thay đồ theo mùa**.

### 1.2 NPC đặc biệt
Marlon, Gil, Wizard (pháp sư), Dwarf, Krobus, Morris, Mr. Qi, Governor, Bouncer, Henchman, ngư dân phụ (`Assorted_Fishermen`). Khoảng 11 bộ (P2).

### 1.3 Chân dung hội thoại (`Content/Portraits/`, P1)
- **30 dân làng × 6–10 biểu cảm**: bình thường, vui, buồn, đặc biệt, yêu, giận, và một số biểu cảm riêng. Gốc 64×64 mỗi ô.
- Biến thể mùa đông và biển: khoảng 50 sheet.
- **Tổng tối thiểu:** khoảng 240 chân dung (30 × 8).

### 1.4 Nhân vật người chơi (`Content/Characters/Farmer/`, `Animations/Farmer/`, P1)
- Thân gốc nam và nữ (+ bản hói, ma-nơ-canh): 4 hướng × khoảng 30 tư thế (đi, cầm đồ, vung công cụ, câu cá, ăn, ngất...).
- `hairstyles`, `hairstyles2`: khoảng 80 kiểu tóc × 4 hướng.
- `shirts`: khoảng 300 áo. `pants`: khoảng 20 quần. `hats`: khoảng 120 mũ. `accessories`: khoảng 30 phụ kiện (râu, kính...).
- `skinColors`, `shoeColors`: bảng màu (giữ dạng palette).
- `Animations/Farmer/Appearance`: công cụ khi cầm và khi vung (rìu, cuốc, cuốc chim, bình tưới, lưỡi hái, kiếm, cần câu 6 frame × 2 góc), vệt vung công cụ (3 hướng × 4 frame).
- **Khuyến nghị mạnh:** dùng Spine, chỉ cần vẽ **1 bộ xương + các mảnh bộ phận**. Tóc, áo, quần, mũ đều là slot thay skin.

### 1.5 Trẻ em và gia đình (P3)
`Baby`, `Toddler`, `Toddler_girl` (+ bản da tối). Chỉ cần khi làm hệ thống kết hôn.

---

## 2. Cốt truyện mới: Bí mật của Người Giữ Mạch (P1, art mới hoàn toàn)
- **Chân dung ông nội (hồn ma):** 6 biểu cảm (hiền, mỉm cười, buồn, nghiêm, đau đớn, tan biến), dạng trong suốt, rễ cây quấn người.
- **Ông nội thời trẻ** (kỹ sư khảo sát) cho các đoạn hồi tưởng: 1 chân dung + 1 sprite.
- **Bà Mạ** (người giữ trước): 1 minh họa thân rễ cây cầm đèn.
- **Kẻ Ăn Mùa:** 1 hình bóng/hiệu ứng (bóng tối, nhiều miệng mờ), không cần sprite đi lại.
- **30 icon kỷ vật** (128×128): mũ thợ mỏ, khăn tay hoa cúc, mũi khoan hóa đá, sổ địa chấn, khế ước xé đôi, sáo xương, chuông đồng, mỏ neo, sổ nợ, hạt giống, kẹp tóc trắng, huy hiệu bạc, bản vẽ nhà, ký họa than chì, bản thảo, bệnh án, vải chỉ xanh, ấm trà, vé xe buýt, hũ cát sáng, sổ điểm danh, bản đồ sao, tấm ảnh mờ, quả bóng da, búp bê rơm, băng cassette, bản nhạc ru, đèn bão, viên bi xanh, vòng hoa cúc dại. Hiện game tạm mượn icon trong `springobjects`.
- **Căn phòng tròn** dưới nhà trang trại: 1 nền (8 cột gỗ chạm hình người, ngọn đèn ở giữa).
- **CG minh họa (1920×1080):** đêm khoan (mũi khoan quấn rễ), Năm Đói (cỏ hóa tro), đứa bé trong gốc cây, chuyến xe đêm, Đêm Không Trăng, **Good End** (vòng tròn đèn của cả làng, hoa nở trái mùa), **Bad End** (ông không chớp mắt, thung lũng mất màu). Tổng 7 CG.

---

## 3. Động vật (`Content/Animals/`, P1)

| Loài | Biến thể | Trưởng thành / con |
|---|---|---|
| Gà | trắng, nâu, xanh, hư không, vàng | 5 + 5 con |
| Vịt, thỏ, đà điểu, khủng long | 1 mỗi loài | + con (thỏ, đà điểu) |
| Bò | trắng, nâu | 2 + 2 con |
| Dê, heo | 1 mỗi loài | + con |
| Cừu | thường, đã xén lông | 2 + 1 con |
| Thú cưng | mèo × 6, chó × 6, rùa × 2 | |
| Ngựa | 1 | |

Mỗi con: 4 hướng × 4 frame đi + ăn, ngủ, sản xuất. **Tổng khoảng 43 sheet.**

---

## 4. Quái vật trong mỏ (`Content/Characters/Monsters/`, P1)
Khoảng 73 sheet, trong đó nhiều bản `_dangerous` (bản khó, có thể chỉ đổi màu):
- **Tầng nông:** Green Slime, Bug, Fly, Grub, Duggy, Rock Crab, Bat, Stone Golem, Wilderness Golem.
- **Tầng băng:** Frost Bat, Dust Spirit, Ghost, Skeleton, Skeleton Mage.
- **Tầng lava:** Lava Bat, Lava Crab, Metal Head, Shadow Brute, Shadow Shaman, Squid Kid, Magma Sprite/Sparker/Duggy, False Magma Cap, Hot Head.
- **Đặc biệt:** Big Slime, Tiger Slime, Mummy, Serpent, Royal Serpent, Pepper Rex, Carbon Ghost, Putrid Ghost, Iridium Bat/Crab/Golem, Armored Bug, Haunted Skull, Spider, Truffle Crab, Lava Lurk, Spiker, Stick Bug, Blue Squid, Dwarvish Sentry, Shadow Sniper/Girl, Frog, Cat, Crow, Fireball.
- **P1 tối thiểu:** khoảng 25 loài dùng ở tầng 1–120 (danh sách trong `Resources/Monsters/Sheets` + `MineMonsterSpawner`).

---

## 5. Công trình (`Content/Buildings/`, P1)
Nhà trang trại (`houses` 3 cấp + mặt nạ sơn), Chuồng gà ×3 cấp, Chuồng bò ×3 cấp, Nhà kho ×2, Silo, Giếng, Cối xay, Chuồng ngựa, Chuồng slime, Ao cá, Nhà kính, Hòm giao hàng, Hòm thư, Bát ăn thú cưng ×3, Cabin cho người chơi khác ×7 kiểu (gỗ, đá, ván, mộc mạc, rơm, bãi biển, hàng xóm), Obelisk ×4 (P2), Đồng hồ vàng (P2), Junimo Hut (P3).
**Tổng khoảng 30 công trình** (bỏ qua các file `_PaintMask`; nếu không giữ tính năng sơn nhà thì không cần mask).

---

## 6. Địa hình và cây cối (`Content/TerrainFeatures/`, `TileSheets/`, P1)
- **Cây rừng:** 4 loại (sồi, phong, thông, cây số 8) × 4 mùa (xuân, hạ, thu, đông) × 5 giai đoạn lớn (hạt → cây non → cây lớn) + gốc cây. Bản `greenRain` là P3.
- **Cây đặc biệt:** cọ ×2, cây nấm, cây huyền bí.
- **Cây ăn quả** (`fruitTrees`): 8 loại × 5 giai đoạn × 4 mùa + trạng thái có quả.
- **Cây trồng** (`crops`): khoảng 45 loại × 4–6 giai đoạn + bản cho thu hoạch (đây là atlas lớn nhất cần vẽ, khoảng 250 hình).
- **Đất:** `hoeDirt`, `hoeDirtDark` (ướt), `hoeDirtSnow`. Mỗi loại 16 biến thể nối viền.
- **Cỏ** (`grass`) theo mùa, **bụi cây** (`bushes`), **mảnh vụn** (`debris`: đá, gỗ, cỏ dại theo mùa), **lối đi/sàn** (`Flooring`, `Flooring_winter`), **thạch nhũ** ×3, `upperCavePlants`.

---

## 7. Tilesheet bản đồ (`Content/Maps/`, P1)
Phần lớn có **4 phiên bản mùa** (`spring_`, `summer_`, `fall_`, `winter_`).

| Tilesheet | Dùng cho | Mùa | Ưu tiên |
|---|---|---|---|
| `outdoorsTileSheet`, `outdoorsTileSheet2`, `outdoorTileSheet_extra` | Nông trại, rừng, núi, đường ray | ×4 | P1 |
| `town` | Thị trấn | ×4 | P1 |
| `beach` | Bãi biển | ×4 | P1 |
| `paths`, `Waterfalls`, `Shadows` | Lối đi, thác, bóng | chung | P1 |
| `townInterior`, `townInterior_2`, `walls_and_floors`, `farmhouse_tiles`, `floors_2`, `wallpapers_2` | Nội thất (cửa hàng, nhà dân, nhà trang trại) | chung | P1 |
| `coopTiles` | Nội thất chuồng | chung | P1 |
| `Mines/mine*.png` | Mỏ: thường, băng, lava, sa mạc, slime, khủng long, quarry + bản `_dark` và `_dangerous` | 22 file | P1 (khoảng 6 bản gốc, còn lại chỉ đổi màu) |
| `Festivals` | Đồ trang trí lễ hội | chung | P2 |
| `DesertTiles`, `DesertTiles_Extended` | Sa mạc | chung | P2 |
| `bathhouse_tiles`, `SewerTiles`, `witchSwampTiles`, `WitchHutTiles`, `ElliottHouseTiles`, `CarolineGreenhouseTiles`, `darkroom_tiles`, `samshowtiles`, `HarveyBalloonTiles`, `sebastianMountainTiles`, `night_market_tilesheet_objects`, `FishingDerbyTiles`, `boatTunnelTiles`, `cave` | Khu vực phụ, sự kiện | chung | P2 |
| `island_tilesheet_1/2`, `Island_*`, `pirates`, `qiNutRoom`, `MovieTheater*`, `JojaRuins`, `bugLandTiles`, `stadium_tiles`, `submarine`, `masteryCaveTilesheet`, `mermaid_house_tiles`, `LeoTreeHouse`, `desert_festival*`, `EmilyDreamscapeTiles`, `nightSceneMaru*` | Đảo, rạp phim, nội dung mở rộng | | P3 |

Ngoài ra là **190 file bản đồ** `.tbin`. Bản thân chúng không phải ảnh, nhưng nếu đổi kích thước ô hay bố cục tilesheet thì phải xuất lại từ Tiled. Giữ nguyên lưới ô thì không cần sửa.

---

## 8. Vật phẩm (P1)
| Atlas | Nội dung | Số lượng (ước tính) |
|---|---|---|
| `Maps/springobjects` (`Resources/Maps`) | Mọi vật phẩm thường: cây trồng, cá, khoáng, món ăn, đồ thủ công, hạt giống, cổ vật | khoảng 900 icon (P1: khoảng 350 thực sự dùng) |
| `TileSheets/Objects_2` | Vật phẩm bổ sung | khoảng 150 |
| `TileSheets/Craftables` | Máy móc, đồ chế tạo lớn (lò nung, thùng ủ, rương, bù nhìn, đèn...) | khoảng 300 (P1: khoảng 60) |
| `TileSheets/tools` | Rìu, cuốc, cuốc chim, bình tưới × 5 cấp (đồng, thép, vàng, iridium), lưỡi hái, cần câu ×5, xô vắt sữa, kéo, thùng rác ×4 cấp | khoảng 45 |
| `TileSheets/weapons` | Kiếm, dao găm, chùy, ná | khoảng 60 |
| `Characters/Farmer/hats`, `boots` (trong springobjects), nhẫn | Trang bị | khoảng 120 mũ, 20 giày, 30 nhẫn |
| `TileSheets/furniture`, `furniture_2/3` + `Front`, `wizard_`, `junimo_`, `retro_`, `joja_`, `mannequin_furniture`, `ChairTiles`, `Mannequins` | Nội thất | khoảng 1.000 món (P2; P1 chỉ cần khoảng 50 món cơ bản trong nhà) |
| `TileSheets/bobbers` | Phao câu | khoảng 40 (P2) |
| `LooseSprites/Fence1/2/3/5`, `Content/Animals` (đồ cho thú) | Hàng rào gỗ, đá, sắt, gỗ cứng | 4 bộ × 16 biến thể nối |
| `TileSheets/SecretNotesImages`, `AquariumFish` | Ghi chú bí mật, cá trong bể | P3 |

---

## 9. Giao diện (UI, P1)
### 9.1 Atlas chung
- `LooseSprites/Cursors` (+ `Cursors2`, `Cursors_1_6`): atlas khổng lồ chứa khung menu, nút, tim, sao chất lượng, icon kỹ năng, mũi tên, hộp chọn, viền... Cần cắt ra và vẽ lại **từng thành phần** (ước tính khoảng 400 mảnh). Đây là phần tốn công nhất của UI.
- `LooseSprites/textBox`, `MenuTiles`: khung hộp thoại, khung menu 9-slice.
- `LooseSprites/font_bold`, `font_colored`, `Content/Fonts/SpriteFont1`, `Resources/Fonts/VietnameseSpriteText`: font bitmap. **Nên thay bằng font TTF có hỗ trợ tiếng Việt** (ví dụ Be Vietnam Pro, Nunito) qua TextMeshPro thay vì vẽ lại.

### 9.2 Màn hình chơi (`Assets/UI/`)
- **Đồng hồ** (`UI/Clock`): khung, kim, 10 chữ số, khung tiền, 4 icon mùa, 8 icon thời tiết, thước nước.
- **Thanh năng lượng và máu** (`Stamina_Top/Mid/Bot`).
- **Thanh công cụ** (`Toolbar_Frame`, `stardew_toolbar_composite`), ô (`Slot_Normal/Selected/Locked`).
- **Túi đồ và menu** (`UI/Inventory`): khung menu 864×664, 9 tab (túi, kỹ năng, xã hội, bản đồ, chế tạo, bộ sưu tập, tùy chọn, thoát, búa), nút đóng/sắp xếp/Junimo, ô trang bị (giày/mũ/nhẫn), thùng rác, chân dung người chơi, icon công cụ.
- **Câu cá** (`UI/Fishing`): thanh dọc, phao, cá, cá trùm, cuộn dây, rãnh, bong bóng, thanh ném, hiệu ứng tóe nước ×8, biểu tượng "!".
- **Con trỏ chuột** (`Resources/Cursors`): 8 loại (mặc định, chờ, tay, quà, nói, xem, thu hoạch, tim) + tay cầm gamepad.
- `TileSheets/BuffsIcons` (khoảng 30 buff), `TileSheets/emotes` (khoảng 20 biểu cảm trên đầu), `LooseSprites/EmoteMenu`, `emojis`, `chatBox` (chat nhiều người chơi).

### 9.3 Menu chức năng
- **Bảng tin** (`LooseSprites/Billboard`): lịch 28 ngày, bảng "Cần giúp đỡ".
- **Gói cộng đồng** (`JunimoNote`, `BundleSprites`, `Resources/UI/JunimoNote`): 6 phòng, icon gói, đồ trang trí.
- **Thư** (`letterBG`, `Resources/Cutscenes/letterBG`), `JojaCDForm`, `SpecialOrdersBoard` (P2).
- **Bản đồ thế giới** (`LooseSprites/map`, `map_summer/fall/winter`): 4 mùa, 1920×1080.
- `PlayerStatusList`, `ForgeMenu`, `tailoring`, `dye_bench`, `PrizeTicketMenu`, `CraneGame`, `boardGame`, `Concessions`, `Movies` (P3).

### 9.4 Màn hình khởi động (`Resources/Startup/`, P1)
Nền tiêu đề, logo, mây (lớn/nhỏ), chim ×4 frame, nút (Mới, Tải, Co-op, Thoát, OK, Ngẫu nhiên), mũi tên, checkbox, slider (track, màu, thumb), hộp chữ, khung menu.
**Tạo nhân vật:** thân, áo, tóc 6 kiểu × 4 hướng, icon giới tính, thú cưng (mèo/chó × 3), **7 ảnh xem trước kiểu nông trại** (Standard, Riverland, Forest, Hills, Wilderness, FourCorners, Beach), khung, hộp quà, hòm giao hàng, nền ngày.

---

## 10. Hiệu ứng (P1)
- `TileSheets/animations`: bụi, tóe nước, lá rơi, vệt vung, mảnh đá vỡ, nước tưới (khoảng 60 chuỗi frame).
- `TileSheets/Projectiles`, `Fireball`, `LooseSprites/temporary_sprites_1` (vụ nổ bom, tia sét...).
- `TileSheets/critters`: bướm, ếch, sóc, chim, thỏ rừng, đom đóm (khoảng 15 sinh vật).
- `LooseSprites/birds`, `parrots`, `Bat`, `GemBird`, `SeaMonster`.
- **Ánh sáng** (`LooseSprites/Lighting` ×9, `LightRays`, `Resources/Maps/rain`): mặt nạ ánh sáng đèn, cửa sổ, tia nắng, mưa. Với 2D không pixel, có thể chuyển sang **Unity 2D Light** và chỉ giữ texture gradient mềm.
- `LooseSprites/shadow`, `swimShadow`, `steamAnimation`.

---

## 11. Cắt cảnh và nền (P2)
- `Resources/Cutscenes/Intro`, `jojacorps` (đoạn mở đầu văn phòng), `Minigames/Intro`.
- Nền trời: `daybg`, `nightbg`, `stardewPanorama`, `Cloudy_Ocean_BG(_Night)`, `Minigames/Clouds`.
- `Minigames/MineCart`, `fall/spring/summer/winter_boatJourneyMap`, `treestrip` (P3).

---

## 12. Tổng hợp khối lượng (ước tính)

| Nhóm | Số đầu việc | Ưu tiên |
|---|---|---|
| Rig Spine nhân vật (30 dân làng + người chơi + khoảng 10 NPC đặc biệt) | khoảng 41 rig + skin mùa | P1 |
| Chân dung hội thoại | khoảng 240 + 6 (ông nội) | P1 |
| Động vật | khoảng 43 sheet | P1 |
| Quái vật | 25 (P1) / 73 (đầy đủ) | P1/P2 |
| Công trình | khoảng 30 | P1 |
| Cây, cây trồng, địa hình | khoảng 500 hình | P1 |
| Tilesheet bản đồ | khoảng 15 sheet × 4 mùa (P1) + khoảng 30 sheet phụ | P1/P2 |
| Icon vật phẩm | khoảng 600 (P1) / khoảng 1.500 (đầy đủ) | P1 |
| Nội thất | khoảng 50 (P1) / khoảng 1.000 (đầy đủ) | P2 |
| UI (cắt từ Cursors + thư mục UI) | khoảng 500 mảnh | P1 |
| Hiệu ứng, ánh sáng | khoảng 100 chuỗi | P1 |
| Cốt truyện mới (ông nội, kỷ vật, CG) | khoảng 50 | P1 |

**Lộ trình gợi ý:**
1. UI + font TTF.
2. Người chơi (Spine) + công cụ.
3. Nông trại (đất, cây trồng, cây, công trình, động vật).
4. Thị trấn + 30 dân làng + chân dung.
5. Mỏ + quái vật.
6. Cốt truyện ông nội.
7. Lễ hội, nội thất và khu phụ.
