// LangData.cs - Tien Len v17 translations (Vietnamese / Thai / Lao).
// Extracted 2026-12-13 from UIManager.cs, OukGame.cs, SnookerGame.cs,
// GameManager.cs (AdManager.cs / Player.cs have no player-facing text;
// ads diagnostics lines intentionally skipped).
// Array order is always [vi, th, lo]. UTF-8 source.
// ByKey: fixed labels, key = label key passed to MakeLabel/MakeButton
// (plus variable keys: ouk/snooker, cardpic/cardsimple, howto_*,
// spin_*, win/lose/draw, winyou/winbot1-3, turn/turn3, on/off,
// langname, roomline0/1/2/4, online/missions/tournament). English in comment.
// ByEnglish: dynamic / plain strings, key = exact English source
// string (fragments keep their leading/trailing spaces/punctuation).
using System.Collections.Generic;

namespace TienLen.Core
{
    public static class LangData
    {
        // key -> [vi, th, lo]
        public static readonly Dictionary<string, string[]> ByKey = new Dictionary<string, string[]>()
        {
            { "adsconsent", new[] { "Quảng cáo cá nhân hoá", "โฆษณาเฉพาะบุคคล", "ໂຄສະນາສ່ວນບຸກຄົນ" } }, // Personalised ads (Settings row)
            { "personalised", new[] { "Cá nhân hoá", "เฉพาะบุคคล", "ສ່ວນບຸກຄົນ" } },
            { "contextual", new[] { "Theo ngữ cảnh", "ตามบริบท", "ຕາມບໍລິບົດ" } },
            { "settings", new[] { "Cài đặt", "ตั้งค่า", "ຕັ້ງຄ່າ" } }, // Settings / SETTINGS
            { "exit", new[] { "Thoát", "ออก", "ອອກ" } }, // Exit / EXIT
            { "bomb", new[] { "BÙM!", "บอมบ์!", "ບອມ!" } }, // BOMB!
            { "play", new[] { "Chơi", "เล่น", "ຫຼິ້ນ" } }, // Play / PLAY
            { "pass", new[] { "Bỏ lượt", "ผ่าน", "ຜ່ານ" } }, // Pass
            { "store", new[] { "Cửa hàng", "ร้านค้า", "ຮ້ານຄ້າ" } }, // Store / SHOP
            { "noads", new[] { "Không quảng cáo", "ไม่มีโฆษณา", "ບໍ່ມີໂຄສະນາ" } }, // No Ads
            { "checkin", new[] { "Điểm danh", "เช็กอิน", "ເຊັກອິນ" } }, // Check-in
            { "friend", new[] { "Bạn bè", "เพื่อน", "ໝູ່" } }, // Friend
            { "inbox", new[] { "Hộp thư", "กล่องข้อความ", "ກ່ອງຂໍ້ຄວາມ" } }, // Inbox
            { "freecoins", new[] { "Xu miễn phí", "เหรียญฟรี", "ຫຼຽນຟຣີ" } }, // Free Coins
            { "hint", new[] { "Cách chơi: chọn phòng, chạm CHƠI, rồi Chơi nhanh", "วิธีเล่น: เลือกห้อง แตะ เล่น แล้วเล่นด่วน", "ວິທີຫຼິ້ນ: ເລືອກຫ້ອງ, ແຕະ ຫຼິ້ນ, ແລ້ວຫຼິ້ນໄວ" } }, // How to play: pick a room, tap PLAY, then Quick play
            { "entry", new[] { "Phí vào", "ค่าเข้า", "ຄ່າເຂົ້າ" } }, // Entry
            { "comingsoon", new[] { "Sắp ra mắt", "เร็ว ๆ นี้", "ໄວໆນີ້" } }, // Coming soon
            { "getcoins", new[] { "NHẬN XU MIỄN PHÍ", "รับเหรียญฟรี", "ຮັບຫຼຽນຟຣີ" } }, // GET FREE COINS
            { "watchad", new[] { "Xem quảng cáo", "ดูโฆษณา", "ເບິ່ງໂຄສະນາ" } }, // Watch Ad
            { "invite", new[] { "Mời bạn bè", "ชวนเพื่อน", "ເຊີນໝູ່" } }, // Invite Friends
            { "buy", new[] { "Mua", "ซื้อ", "ຊື້" } }, // Buy
            { "coinpackages", new[] { "GÓI XU", "แพ็กเหรียญ", "ແພັກຫຼຽນ" } }, // COIN PACKAGES
            { "frame", new[] { "Khung", "กรอบ", "ກອບ" } }, // Frames (also Frame)
            { "cardtype", new[] { "Chọn loại bài", "เลือกแบบไพ่", "ເລືອກແບບໄພ້" } }, // Choose card type
            { "winreward", new[] { "PHẦN THƯỞNG THẮNG", "รางวัลชนะ", "ລາງວັນຊະນະ" } }, // WIN REWARD
            { "selected", new[] { "ĐÃ CHỌN", "เลือกแล้ว", "ເລືອກແລ້ວ" } }, // SELECTED
            { "playagain", new[] { "CHƠI LẠI", "เล่นอีกครั้ง", "ຫຼິ້ນອີກ" } }, // PLAY AGAIN / Play Again
            { "mainmenu", new[] { "Sảnh chính", "ล็อบบี้", "ຫ້ອງຫຼັກ" } }, // LOBBY / Main Menu
            { "profile", new[] { "HỒ SƠ", "โปรไฟล์", "ໂປຣໄຟລ໌" } }, // PROFILE
            { "wins", new[] { "Thắng:", "ชนะ:", "ຊະນະ:" } }, // Wins:
            { "avatar", new[] { "Ảnh đại diện", "รูปโปรไฟล์", "ຮູບໂປຣໄຟລ໌" } }, // Avatar
            { "checkintitle", new[] { "ĐIỂM DANH HẰNG NGÀY", "เช็กอินรายวัน", "ເຊັກອິນປະຈໍາວັນ" } }, // DAILY CHECK-IN
            { "checkinsub", new[] { "Quay lại mỗi ngày - ngày 7 thưởng nhiều nhất!", "กลับมาทุกวัน - วันที่ 7 ได้รางวัลมากสุด!", "ກັບມາທຸກມື້ - ມື້ທີ 7 ໄດ້ລາງວັນຫຼາຍສຸດ!" } }, // Come back every day - day 7 pays the most!
            { "day", new[] { "Ngày", "วัน", "ມື້" } }, // Day
            { "coins", new[] { "xu", "เหรียญ", "ຫຼຽນ" } }, // coins
            { "special", new[] { "ĐẶC BIỆT!", "พิเศษ!", "ພິເສດ!" } }, // SPECIAL!
            { "received", new[] { "ĐÃ NHẬN", "รับแล้ว", "ຮັບແລ້ວ" } }, // RECEIVED
            { "today", new[] { "Hôm nay", "วันนี้", "ມື້ນີ້" } }, // Today
            { "claimcoins", new[] { "Nhận", "รับ", "ຮັບ" } }, // Claim
            { "jointitle", new[] { "VÀO BÀN", "เข้าโต๊ะ", "ເຂົ້າໂຕະ" } }, // JOIN TABLE
            { "variant", new[] { "Phòng:", "ห้อง:", "ຫ້ອງ:" } }, // Room:
            { "players", new[] { "Số người chơi:", "จำนวนผู้เล่น:", "ຈຳນວນຜູ້ຫຼິ້ນ:" } }, // Number of players:
            { "players4", new[] { "4 người chơi", "4 ผู้เล่น", "4 ຜູ້ຫຼິ້ນ" } }, // 4 players
            { "modelabel", new[] { "Chọn chế độ chơi:", "เลือกโหมดเกม:", "ເລືອກໂໝດເກມ:" } }, // Choose a game mode:
            { "quickplay", new[] { "CHƠI NHANH", "เล่นด่วน", "ຫຼິ້ນໄວ" } }, // QUICK PLAY
            { "system", new[] { "Hệ thống", "ระบบ", "ລະບົບ" } }, // System
            { "music", new[] { "Nhạc", "เพลง", "ເພງ" } }, // Music
            { "sound", new[] { "Âm thanh", "เสียง", "ສຽງ" } }, // Sound
            { "energy", new[] { "Chế độ tiết kiệm pin", "โหมดประหยัดพลังงาน", "ໂໝດປະຢັດພະລັງງານ" } }, // Energy saving mode
            { "language", new[] { "Đổi ngôn ngữ", "เปลี่ยนภาษา", "ປ່ຽນພາສາ" } }, // Change language
            { "ouk", new[] { "Cờ Ốc", "หมากรุกเขมร", "ໝາກຮຸກເຂມນ" } }, // Khmer Chess
            { "snooker", new[] { "Snooker", "Snooker", "Snooker" } }, // Snooker
            { "cardpic", new[] { "Cổ điển", "คลาสสิก", "ຄລາສສິກ" } }, // Classic
            { "cardsimple", new[] { "Hoạt hình", "การ์ตูน", "ກາຕູນ" } }, // Cartoon
            { "howto_ouk", new[] { "Cờ Ốc - chiếu bí vua đối thủ để thắng.", "หมากรุกเขมร - รุกฆาตราชาฝ่ายตรงข้ามเพื่อชนะ", "ໝາກຮຸກເຂມນ - ຈັບກະສັດສັດຕູເພື່ອຊະນະ" } }, // Khmer chess - checkmate the enemy king to win.
            { "howto_snooker", new[] { "Đánh bi 1-6 theo thứ tự. Vào bi = đánh tiếp, trượt = mất lượt.", "แทงลูก 1-6 ตามลำดับ ลงลูก = แทงต่อ พลาด = เปลี่ยนตา", "ຕີບານ 1-6 ຕາມລໍາດັບ ລົງບານ = ຕີຕໍ່ ພາດ = ປ່ຽນຕາ" } }, // Pot balls 1-6 in order. Pot = shoot again, miss = turn passes.
            { "undo", new[] { "HOÀN TÁC", "เลิกทำ", "ຍົກເລີກ" } }, // UNDO
            { "hintbtn", new[] { "GỢI Ý", "คำใบ้", "ຄໍາແນະນໍາ" } }, // HINT
            { "resign", new[] { "ĐẦU HÀNG", "ยอมแพ้", "ຍອມແພ້" } }, // RESIGN
            { "shoot", new[] { "ĐÁNH", "แทง", "ຕີ" } }, // SHOOT
            { "cue", new[] { "CÂY CƠ", "ไม้คิว", "ໄມ້ຄິວ" } }, // CUE
            { "power", new[] { "LỰC", "แรง", "ແຮງ" } }, // POWER
            { "spin_top", new[] { "Trên: đẩy theo -", "บน: ตาม -", "ເທິງ: ຕາມ -" } }, // Top: follow -
            { "spin_bottom", new[] { "Dưới: kéo lùi -", "ล่าง: ดึงกลับ -", "ລຸ່ມ: ດຶງກັບ -" } }, // Bottom: draw -
            { "spin_sides", new[] { "Bên: xoáy -", "ข้าง: ไซด์ -", "ຂ້າງ: ໝຸນ -" } }, // Sides: english -
            { "draw", new[] { "HÒA", "เสมอ", "ສະເໝີ" } }, // DRAW
            { "win", new[] { "BẠN THẮNG!", "คุณชนะ!", "ເຈົ້າຊະນະ!" } }, // YOU WIN!
            { "lose", new[] { "BẠN THUA", "คุณแพ้", "ເຈົ້າແພ້" } }, // YOU LOSE
            { "winyou", new[] { "BẠN THẮNG!", "คุณชนะ!", "ເຈົ້າຊະນະ!" } }, // YOU WIN!
            { "winbot1", new[] { "Bot 1 thắng!", "บอท 1 ชนะ!", "ບອດ 1 ຊະນະ!" } }, // Bot 1 wins!
            { "winbot2", new[] { "Bot 2 thắng!", "บอท 2 ชนะ!", "ບອດ 2 ຊະນະ!" } }, // Bot 2 wins!
            { "winbot3", new[] { "Bot 3 thắng!", "บอท 3 ชนะ!", "ບອດ 3 ຊະນະ!" } }, // Bot 3 wins!
            { "turn", new[] { "Lượt của bạn", "ตาของคุณ", "ຕາຂອງເຈົ້າ" } }, // Your turn
            { "turn3", new[] { "Lượt của bạn - phải đánh 3 Bích", "ตาของคุณ - ต้องลง 3 โพดำ", "ຕາຂອງເຈົ້າ - ຕ້ອງລົງ 3 ໂພດໍາ" } }, // Your turn - you MUST play the 3 of Spades
            { "on", new[] { "BẬT", "เปิด", "ເປີດ" } }, // ON
            { "off", new[] { "TẮT", "ปิด", "ປິດ" } }, // OFF
            { "langname", new[] { "Tiếng Việt", "ไทย", "ລາວ" } }, // English (language value)
            { "roomline0", new[] { "Phòng: Fun   -   Thắng +3,000 / Thua -1,000", "ห้อง: Fun   -   ชนะ +3,000 / แพ้ -1,000", "ຫ້ອງ: Fun   -   ຊະນະ +3,000 / ແພ້ -1,000" } }, // Room: Fun   -   Win +3,000 / Lose -1,000
            { "roomline1", new[] { "Phòng: Pro   -   Thắng +30,000 / Thua -10,000", "ห้อง: Pro   -   ชนะ +30,000 / แพ้ -10,000", "ຫ້ອງ: Pro   -   ຊະນະ +30,000 / ແພ້ -10,000" } }, // Room: Pro   -   Win +30,000 / Lose -10,000
            { "roomline2", new[] { "Phòng: VIP   -   Thắng +300,000 / Thua -100,000", "ห้อง: VIP   -   ชนะ +300,000 / แพ้ -100,000", "ຫ້ອງ: VIP   -   ຊະນະ +300,000 / ແພ້ -100,000" } }, // Room: VIP   -   Win +300,000 / Lose -100,000
            { "roomline4", new[] { "Phòng: LEGEND   -   Thắng +3,000,000 / Thua -1,000,000", "ห้อง: LEGEND   -   ชนะ +3,000,000 / แพ้ -1,000,000", "ຫ້ອງ: LEGEND   -   ຊະນະ +3,000,000 / ແພ້ -1,000,000" } }, // Room: LEGEND   -   Win +3,000,000 / Lose -1,000,000
            { "online", new[] { "ONLINE", "ONLINE", "ONLINE" } }, // ONLINE (lobby button)
            { "missions", new[] { "NHIỆM VỤ", "ภารกิจ", "ພາລະກິດ" } }, // MISSIONS (lobby button)
            { "tournament", new[] { "GIẢI ĐẤU", "ทัวร์นาเมนต์", "ການແຂ່ງຂັນ" } }, // TOURNAMENT (lobby button)
        };

        // exact English -> [vi, th, lo]
        public static readonly Dictionary<string, string[]> ByEnglish = new Dictionary<string, string[]>()
        {
            { "Lv 1", new[] { "Lv 1", "Lv 1", "Lv 1" } },
            { "Lv ", new[] { "Lv ", "Lv ", "Lv " } },
            { "Coins: ", new[] { "Xu: ", "เหรียญ: ", "ຫຼຽນ: " } },
            { "Classic Vietnamese Card Game  -  2-4 Players", new[] { "Bài Tiến Lên cổ điển  -  2-4 người chơi", "เกมไพ่เวียดนามคลาสสิก  -  ผู้เล่น 2-4 คน", "ເກມໄພ້ຫວຽດນາມຄລາສສິກ  -  ຜູ້ຫຼິ້ນ 2-4 ຄົນ" } },
            { "Entry ", new[] { "Phí vào ", "ค่าเข้า ", "ຄ່າເຂົ້າ " } },
            { "Entry", new[] { "Phí vào", "ค่าเข้า", "ຄ່າເຂົ້າ" } },
            { "+5,000 coins", new[] { "+5,000 xu", "+5,000 เหรียญ", "+5,000 ຫຼຽນ" } },
            { "+10,000 / friend", new[] { "+10,000 / bạn", "+10,000 / เพื่อน", "+10,000 / ໝູ່" } },
            { "COIN PACKAGES", new[] { "GÓI XU", "แพ็กเหรียญ", "ແພັກຫຼຽນ" } },
            { "BUY", new[] { "MUA", "ซื้อ", "ຊື້" } },
            { " coins", new[] { " xu", " เหรียญ", " ຫຼຽນ" } },
            { "\ncoins", new[] { "\nxu", "\nเหรียญ", "\nຫຼຽນ" } },
            { "BACK", new[] { "QUAY LẠI", "กลับ", "ກັບຄືນ" } },
            { "SELECTED", new[] { "ĐÃ CHỌN", "เลือกแล้ว", "ເລືອກແລ້ວ" } },
            { "OWNED", new[] { "ĐÃ CÓ", "มีแล้ว", "ມີແລ້ວ" } },
            { "FREE", new[] { "MIỄN PHÍ", "ฟรี", "ຟຣີ" } },
            { "Coin purchases come in a later version", new[] { "Mua xu sẽ có ở phiên bản sau", "การซื้อเหรียญจะมาในเวอร์ชันถัดไป", "ການຊື້ຫຼຽນຈະມີໃນເວີຊັນຕໍ່ໄປ" } },
            { "Not enough coins - need ", new[] { "Không đủ xu - cần ", "เหรียญไม่พอ - ต้องใช้ ", "ຫຼຽນບໍ່ພໍ - ຕ້ອງການ " } },
            { "Frame bought!", new[] { "Đã mua khung!", "ซื้อกรอบแล้ว!", "ຊື້ກອບແລ້ວ!" } },
            { "Deck bought!", new[] { "Đã mua bộ bài!", "ซื้อสำรับแล้ว!", "ຊື້ຊຸດໄພ້ແລ້ວ!" } },
            { "Rewards stack  -  No purchase required for ad & invite", new[] { "Phần thưởng cộng dồn  -  Xem quảng cáo & mời bạn không cần mua", "รางวัลสะสมได้  -  ดูโฆษณาและชวนเพื่อนไม่ต้องซื้อ", "ລາງວັນສະສົມໄດ້  -  ເບິ່ງໂຄສະນາ ແລະ ເຊີນໝູ່ບໍ່ຕ້ອງຊື້" } },
            { "YOU WIN!", new[] { "BẠN THẮNG!", "คุณชนะ!", "ເຈົ້າຊະນະ!" } },
            { "YOU LOSE", new[] { "BẠN THUA", "คุณแพ้", "ເຈົ້າແພ້" } },
            { "DRAW", new[] { "HÒA", "เสมอ", "ສະເໝີ" } },
            { "DRAW - no winner", new[] { "HÒA - không có người thắng", "เสมอ - ไม่มีผู้ชนะ", "ສະເໝີ - ບໍ່ມີຜູ້ຊະນະ" } },
            { " coins won", new[] { " xu thắng", " เหรียญที่ชนะ", " ຫຼຽນທີ່ຊະນະ" } },
            { "Khmer chess - checkmate the enemy king to win.", new[] { "Cờ Ốc - chiếu bí vua đối thủ để thắng.", "หมากรุกเขมร - รุกฆาตราชาฝ่ายตรงข้ามเพื่อชนะ", "ໝາກຮຸກເຂມນ - ຈັບກະສັດສັດຕູເພື່ອຊະນະ" } },
            { "Pot balls 1-6 in order. Pot = shoot again, miss = turn passes.", new[] { "Đánh bi 1-6 theo thứ tự. Vào bi = đánh tiếp, trượt = mất lượt.", "แทงลูก 1-6 ตามลำดับ ลงลูก = แทงต่อ พลาด = เปลี่ยนตา", "ຕີບານ 1-6 ຕາມລໍາດັບ ລົງບານ = ຕີຕໍ່ ພາດ = ປ່ຽນຕາ" } },
            { "Room: ", new[] { "Phòng: ", "ห้อง: ", "ຫ້ອງ: " } },
            { "   -   Win +", new[] { "   -   Thắng +", "   -   ชนะ +", "   -   ຊະນະ +" } },
            { " / Lose -", new[] { " / Thua -", " / แพ้ -", " / ແພ້ -" } },
            { "Store: coming in a later version", new[] { "Cửa hàng: sẽ có ở phiên bản sau", "ร้านค้า: จะมาในเวอร์ชันถัดไป", "ຮ້ານຄ້າ: ຈະມີໃນເວີຊັນຕໍ່ໄປ" } },
            { "Friend list: coming in a later version", new[] { "Danh sách bạn: sẽ có ở phiên bản sau", "รายชื่อเพื่อน: จะมาในเวอร์ชันถัดไป", "ລາຍຊື່ໝູ່: ຈະມີໃນເວີຊັນຕໍ່ໄປ" } },
            { "Inbox is empty", new[] { "Hộp thư trống", "กล่องข้อความว่าง", "ກ່ອງຂໍ້ຄວາມຫວ່າງ" } },
            { "Loading ad...", new[] { "Đang tải quảng cáo...", "กำลังโหลดโฆษณา...", "ກໍາລັງໂຫຼດໂຄສະນາ..." } },
            { "No ad ready, try again", new[] { "Chưa có quảng cáo, thử lại sau", "ยังไม่มีโฆษณา ลองอีกครั้ง", "ຍັງບໍ່ມີໂຄສະນາ, ລອງໃໝ່" } },
            { "+5,000 coins!", new[] { "+5,000 xu!", "+5,000 เหรียญ!", "+5,000 ຫຼຽນ!" } },
            { "Play Tien Len with me! ", new[] { "Chơi Tiến Lên với tôi! ", "มาเล่น Tien Len กับฉัน! ", "ມາຫຼິ້ນ Tien Len ກັບຂ້ອຍ! " } },
            { "Invite a friend", new[] { "Mời một người bạn", "ชวนเพื่อน", "ເຊີນໝູ່" } },
            { "Shared! +10,000 coins", new[] { "Đã chia sẻ! +10,000 xu", "แชร์แล้ว! +10,000 เหรียญ", "ແບ່ງປັນແລ້ວ! +10,000 ຫຼຽນ" } },
            { "You", new[] { "Bạn", "คุณ", "ເຈົ້າ" } },
            { "Record: Tien Len ", new[] { "Thành tích: Tiến Lên ", "สถิติ: Tien Len ", "ສະຖິຕິ: Tien Len " } },
            { " • Ouk ", new[] { " • Ouk ", " • Ouk ", " • Ouk " } },
            { " • Snooker ", new[] { " • Snooker ", " • Snooker ", " • Snooker " } },
            { "Your name...", new[] { "Tên của bạn...", "ชื่อของคุณ...", "ຊື່ຂອງເຈົ້າ..." } },
            { "Number of games:", new[] { "Số ván:", "จำนวนเกม:", "ຈຳນວນເກມ:" } },
            { "Not enough coins for ", new[] { "Không đủ xu cho phòng ", "เหรียญไม่พอสำหรับห้อง ", "ຫຼຽນບໍ່ພໍສໍາລັບຫ້ອງ " } },
            { " - need ", new[] { " - cần ", " - ต้องใช้ ", " - ຕ້ອງການ " } },
            { ". Pick a smaller room.", new[] { ". Hãy chọn phòng nhỏ hơn.", " เลือกห้องที่เล็กกว่า", " ເລືອກຫ້ອງທີ່ນ້ອຍກວ່າ" } },
            { " - pick a smaller room.", new[] { " - hãy chọn phòng nhỏ hơn.", " - เลือกห้องที่เล็กกว่า", " - ເລືອກຫ້ອງທີ່ນ້ອຍກວ່າ" } },
            { "ON", new[] { "BẬT", "เปิด", "ເປີດ" } },
            { "OFF", new[] { "TẮT", "ปิด", "ປິດ" } },
            { "Classic", new[] { "Cổ điển", "คลาสสิก", "ຄລາສສິກ" } },
            { "Cartoon", new[] { "Hoạt hình", "การ์ตูน", "ກາຕູນ" } },
            { "English", new[] { "Tiếng Anh", "อังกฤษ", "ອັງກິດ" } },
            { "Language", new[] { "Ngôn ngữ", "ภาษา", "ພາສາ" } },
            { "Change language", new[] { "Đổi ngôn ngữ", "เปลี่ยนภาษา", "ປ່ຽນພາສາ" } },
            { "Your turn", new[] { "Lượt của bạn", "ตาของคุณ", "ຕາຂອງເຈົ້າ" } },
            { "Your turn - you MUST play the 3 of Spades", new[] { "Lượt của bạn - phải đánh 3 Bích", "ตาของคุณ - ต้องลง 3 โพดำ", "ຕາຂອງເຈົ້າ - ຕ້ອງລົງ 3 ໂພດໍາ" } },
            { " cards", new[] { " lá", " ใบ", " ໃບ" } },
            { "W ", new[] { "Thắng ", "ชนะ ", "ຊະນະ " } },
            { " L - ", new[] { " Thua - ", " แพ้ - ", " ແພ້ - " } },
            { " left", new[] { " ván còn lại", " เกมที่เหลือ", " ເກມທີ່ເຫຼືອ" } },
            { "SET WON ", new[] { "THẮNG SET ", "ชนะเซ็ต ", "ຊະນະເຊັດ " } },
            { "SET LOST ", new[] { "THUA SET ", "แพ้เซ็ต ", "ແພ້ເຊັດ " } },
            { "SET DRAW ", new[] { "HÒA SET ", "เสมอเซ็ต ", "ສະເໝີເຊັດ " } },
            { "YOU WIN! ", new[] { "BẠN THẮNG! ", "คุณชนะ! ", "ເຈົ້າຊະນະ! " } },
            { " wins. ", new[] { " thắng. ", " ชนะ ", " ຊະນະ " } },
            { " wins!", new[] { " thắng!", " ชนะ!", " ຊະນະ!" } },
            { "(Instant win!) ", new[] { "(Tới trắng!) ", "(ชนะทันที!) ", "(ຊະນະທັນທີ!) " } },
            { " coins\nCoins: ", new[] { " xu\nXu: ", " เหรียญ\nเหรียญ: ", " ຫຼຽນ\nຫຼຽນ: " } },
            { "\nNo coins? Tap 'Free Coins' in the menu.", new[] { "\nHết xu? Chạm 'Xu miễn phí' trong menu.", "\nเหรียญหมด? แตะ 'เหรียญฟรี' ในเมนู", "\nຫຼຽນໝົດ? ແຕະ 'ຫຼຽນຟຣີ' ໃນເມນູ" } },
            { "Tap a card first, then tap Play", new[] { "Chạm chọn một lá trước, rồi chạm Đánh", "แตะเลือกไพ่ก่อน แล้วแตะ เล่น", "ແຕະເລືອກໄພ້ກ່ອນ, ແລ້ວແຕະ ຫຼິ້ນ" } },
            { "Not a valid combo", new[] { "Bộ bài không hợp lệ", "ชุดไพ่ไม่ถูกต้อง", "ຊຸດໄພ້ບໍ່ຖືກຕ້ອງ" } },
            { "First turn: you must play the 3 of Spades", new[] { "Lượt đầu: phải đánh 3 Bích", "ตาแรก: ต้องลง 3 โพดำ", "ຕາທໍາອິດ: ຕ້ອງລົງ 3 ໂພດໍາ" } },
            { "Too weak - cannot beat the table", new[] { "Quá yếu - không chặn được bài trên bàn", "อ่อนเกินไป - สู้ไพ่บนโต๊ะไม่ได้", "ອ່ອນເກີນໄປ - ສູ້ໄພ້ເທິງໂຕະບໍ່ໄດ້" } },
            { "You are leading - you cannot pass", new[] { "Bạn đang dẫn đầu - không thể bỏ lượt", "คุณเป็นผู้นำ - ผ่านไม่ได้", "ເຈົ້າເປັນຜູ້ນໍາ - ຜ່ານບໍ່ໄດ້" } },
            { " passes", new[] { " bỏ lượt", " ผ่าน", " ຜ່ານ" } },
            { " starts (has the 3 of Spades)", new[] { " đi trước (có 3 Bích)", " เริ่มก่อน (มี 3 โพดำ)", " ເລີ່ມກ່ອນ (ມີ 3 ໂພດໍາ)" } },
            { "New round - ", new[] { "Vòng mới - ", "รอบใหม่ - ", "ຮອບໃໝ່ - " } },
            { " leads", new[] { " dẫn đầu", " นำ", " ນໍາ" } },
            { " leads (won the last game)", new[] { " đi trước (thắng ván trước)", " นำ (ชนะเกมที่แล้ว)", " ນໍາ (ຊະນະເກມທີ່ແລ້ວ)" } },
            { " played ", new[] { " đã đánh ", " ลงไพ่ ", " ລົງໄພ້ " } },
            { " card(s)", new[] { " lá", " ใบ", " ໃບ" } },
            { "KHMER CHESS", new[] { "CỜ ỐC", "หมากรุกเขมร", "ໝາກຮຸກເຂມນ" } },
            { "Captured", new[] { "Quân đã ăn", "ตัวที่จับได้", "ໂຕທີ່ຈັບໄດ້" } },
            { "You play White and move first. Checkmate the bot's\nKhoun (King) to win.\n\nKhoun: 1 step any way - Neang: 1 step diagonally\nRua: straight, any distance - Ma: L-shape\nTrey: 1 step diagonally or forward - Bia: 1 step\nforward, captures diagonally, becomes Neang\non the 6th rank.\n\nWin +5,000 coins - lose -5,000 coins.", new[] { "Bạn cầm quân Trắng và đi trước. Chiếu bí\nKhoun (Vua) của bot để thắng.\n\nKhoun: 1 ô mọi hướng - Neang: 1 ô chéo\nRua: đi thẳng, xa tùy ý - Ma: hình chữ L\nTrey: 1 ô chéo hoặc tiến - Bia: 1 ô\ntiến, ăn chéo, thành Neang\nở hàng thứ 6.\n\nThắng +5,000 xu - thua -5,000 xu.", "คุณเล่นฝ่ายขาวและเดินก่อน รุกฆาต\nKhoun (ราชา) ของบอทเพื่อชนะ\n\nKhoun: 1 ช่องทุกทิศ - Neang: 1 ช่องแนวทแยง\nRua: ตรง ไกลเท่าใดก็ได้ - Ma: รูปตัว L\nTrey: 1 ช่องแนวทแยงหรือเดินหน้า - Bia: 1 ช่อง\nเดินหน้า กินแนวทแยง กลายเป็น Neang\nที่แถวที่ 6\n\nชนะ +5,000 เหรียญ - แพ้ -5,000 เหรียญ", "ເຈົ້າຫຼິ້ນຝ່າຍຂາວ ແລະ ເດີນກ່ອນ ຈັບ\nKhoun (ກະສັດ) ຂອງບອດເພື່ອຊະນະ\n\nKhoun: 1 ຊ່ອງທຸກທິດ - Neang: 1 ຊ່ອງສະຫຼຽງ\nRua: ກົງ ໄກປານໃດກໍໄດ້ - Ma: ຮູບຕົວ L\nTrey: 1 ຊ່ອງສະຫຼຽງ ຫຼື ໄປໜ້າ - Bia: 1 ຊ່ອງ\nໄປໜ້າ ກິນສະຫຼຽງ ກາຍເປັນ Neang\nຢູ່ແຖວທີ 6\n\nຊະນະ +5,000 ຫຼຽນ - ແພ້ -5,000 ຫຼຽນ" } },
            { "Games:", new[] { "Số ván:", "จำนวนเกม:", "ຈຳນວນເກມ:" } },
            { "PLAY", new[] { "CHƠI", "เล่น", "ຫຼິ້ນ" } },
            { "PLAY AGAIN", new[] { "CHƠI LẠI", "เล่นอีกครั้ง", "ຫຼິ້ນອີກ" } },
            { "LOBBY", new[] { "Sảnh chính", "ล็อบบี้", "ຫ້ອງຫຼັກ" } },
            { "Bot's turn", new[] { "Lượt của bot", "ตาของบอท", "ຕາຂອງບອດ" } },
            { "You play White - tap one of your pieces", new[] { "Bạn cầm quân Trắng - chạm một quân của bạn", "คุณเล่นฝ่ายขาว - แตะตัวหมากของคุณ", "ເຈົ້າຫຼິ້ນຝ່າຍຂາວ - ແຕະໂຕໝາກຂອງເຈົ້າ" } },
            { "Bot", new[] { "Bot", "บอท", "ບອດ" } },
            { "You win! Checkmate!", new[] { "Bạn thắng! Chiếu bí!", "คุณชนะ! รุกฆาต!", "ເຈົ້າຊະນະ! ຈັບກະສັດ!" } },
            { "Bot wins! Checkmate!", new[] { "Bot thắng! Chiếu bí!", "บอทชนะ! รุกฆาต!", "ບອດຊະນະ! ຈັບກະສັດ!" } },
            { "Draw! Stalemate - no legal moves", new[] { "Hòa! Hết nước đi hợp lệ", "เสมอ! ไม่มีตาเดินที่ถูกต้อง", "ສະເໝີ! ບໍ່ມີຕາເດີນທີ່ຖືກຕ້ອງ" } },
            { " is in check!", new[] { " đang bị chiếu!", " กำลังถูกรุก!", ": ກະສັດກໍາລັງຖືກຮຸກ!" } },
            { "DRAW!", new[] { "HÒA!", "เสมอ!", "ສະເໝີ!" } },
            { "BOT WINS!", new[] { "BOT THẮNG!", "บอทชนะ!", "ບອດຊະນະ!" } },
            { "No legal moves left", new[] { "Không còn nước đi hợp lệ", "ไม่มีตาเดินที่ถูกต้องเหลือ", "ບໍ່ມີຕາເດີນທີ່ຖືກຕ້ອງເຫຼືອ" } },
            { "Checkmate - the bot's Khoun is trapped", new[] { "Chiếu bí - Khoun của bot bị vây", "รุกฆาต - Khoun ของบอทถูกล้อม", "ຈັບກະສັດ - Khoun ຂອງບອດຖືກລ້ອມ" } },
            { "Checkmate - your Khoun is trapped", new[] { "Chiếu bí - Khoun của bạn bị vây", "รุกฆาต - Khoun ของคุณถูกล้อม", "ຈັບກະສັດ - Khoun ຂອງເຈົ້າຖືກລ້ອມ" } },
            { "No moves to undo yet", new[] { "Chưa có nước đi để hoàn tác", "ยังไม่มีตาเดินให้เลิกทำ", "ຍັງບໍ່ມີຕາເດີນໃຫ້ຍົກເລີກ" } },
            { "Undone - your turn", new[] { "Đã hoàn tác - lượt của bạn", "เลิกทำแล้ว - ตาของคุณ", "ຍົກເລີກແລ້ວ - ຕາຂອງເຈົ້າ" } },
            { "Hint: ", new[] { "Gợi ý: ", "คำใบ้: ", "ຄໍາແນະນໍາ: " } },
            { "You resigned - Bot wins", new[] { "Bạn đầu hàng - Bot thắng", "คุณยอมแพ้ - บอทชนะ", "ເຈົ້າຍອມແພ້ - ບອດຊະນະ" } },
            { "You captured: ", new[] { "Bạn đã ăn: ", "คุณจับได้: ", "ເຈົ້າຈັບໄດ້: " } },
            { "Bot captured: ", new[] { "Bot đã ăn: ", "บอทจับได้: ", "ບອດຈັບໄດ້: " } },
            { "Moves: ", new[] { "Nước đi: ", "ตาเดิน: ", "ຕາເດີນ: " } },
            { "That piece has no legal moves", new[] { "Quân đó không có nước đi hợp lệ", "ตัวนั้นไม่มีตาเดินที่ถูกต้อง", "ໂຕນັ້ນບໍ່ມີຕາເດີນທີ່ຖືກຕ້ອງ" } },
            { "UNDO", new[] { "HOÀN TÁC", "เลิกทำ", "ຍົກເລີກ" } },
            { "HINT", new[] { "GỢI Ý", "คำใบ้", "ຄໍາແນະນໍາ" } },
            { "RESIGN", new[] { "ĐẦU HÀNG", "ยอมแพ้", "ຍອມແພ້" } },
            { "EXIT", new[] { "THOÁT", "ออก", "ອອກ" } },
            { "Gold Dragon", new[] { "Rồng Vàng", "มังกรทอง", "ມັງກອນຄໍາ" } },
            { "Emerald", new[] { "Ngọc Lục Bảo", "มรกต", "ມໍຣະກົດ" } },
            { "Red-Black", new[] { "Đỏ-Đen", "แดง-ดำ", "ແດງ-ດໍາ" } },
            { "Classic Wood", new[] { "Gỗ Cổ Điển", "ไม้คลาสสิก", "ໄມ້ຄລາສສິກ" } },
            { "Easy", new[] { "Dễ", "ง่าย", "ງ່າຍ" } },
            { "Medium", new[] { "Trung bình", "ปานกลาง", "ປານກາງ" } },
            { "Pro", new[] { "Pro", "Pro", "Pro" } },
            { "Just starting", new[] { "Mới bắt đầu", "เพิ่งเริ่มเล่น", "ຫາກໍເລີ່ມຫຼິ້ນ" } },
            { "Plays well", new[] { "Chơi tốt", "เล่นเก่ง", "ຫຼິ້ນເກັ່ງ" } },
            { "Very strong!", new[] { "Rất mạnh!", "เก่งมาก!", "ເກັ່ງຫຼາຍ!" } },
            { "Choose your cue", new[] { "Chọn cây cơ của bạn", "เลือกไม้คิวของคุณ", "ເລືອກໄມ້ຄິວຂອງເຈົ້າ" } },
            { "SPIN", new[] { "XOÁY", "สปิน", "ໝຸນ" } },
            { "Top: follow -", new[] { "Trên: đẩy theo -", "บน: ตาม -", "ເທິງ: ຕາມ -" } },
            { "Bottom: draw -", new[] { "Dưới: kéo lùi -", "ล่าง: ดึงกลับ -", "ລຸ່ມ: ດຶງກັບ -" } },
            { "Sides: english -", new[] { "Bên: xoáy -", "ข้าง: ไซด์ -", "ຂ້າງ: ໝຸນ -" } },
            { "CENTRE", new[] { "GIỮA", "กลาง", "ກາງ" } },
            { "DONE", new[] { "XONG", "เสร็จ", "ແລ້ວ" } },
            { "BALLS ROLLING", new[] { "BI ĐANG LĂN", "ลูกกำลังกลิ้ง", "ບານກໍາລັງກິ້ງ" } },
            { "PRACTICE", new[] { "LUYỆN TẬP", "ฝึกซ้อม", "ຝຶກຊ້ອມ" } },
            { "YOUR TURN", new[] { "LƯỢT CỦA BẠN", "ตาของคุณ", "ຕາຂອງເຈົ້າ" } },
            { "'S TURN", new[] { " ĐÁNH", " แทง", " ຕີ" } },
            { "Ball to pot: ", new[] { "Bi cần đánh: ", "ลูกที่ต้องแทง: ", "ບານທີ່ຕ້ອງຕີ: " } },
            { "POWER", new[] { "LỰC", "แรง", "ແຮງ" } },
            { "SHOOT", new[] { "ĐÁNH", "แทง", "ຕີ" } },
            { "CUE", new[] { "CÂY CƠ", "ไม้คิว", "ໄມ້ຄິວ" } },
            { "6 balls, numbered 1 to 6\nPot in order, smallest first\nPot = shoot again, miss = bot's turn\nFirst to pot all 6 wins\nWin +5,000 coins - lose -5,000 coins", new[] { "6 bi, đánh số 1 đến 6\nĐánh theo thứ tự, nhỏ trước\nVào bi = đánh tiếp, trượt = lượt bot\nAi vào hết 6 bi trước sẽ thắng\nThắng +5,000 xu - thua -5,000 xu", "ลูก 6 ลูก หมายเลข 1 ถึง 6\nแทงตามลำดับ เล็กก่อน\nลงลูก = แทงต่อ พลาด = ตาของบอท\nใครลงครบ 6 ลูกก่อนชนะ\nชนะ +5,000 เหรียญ - แพ้ -5,000 เหรียญ", "ບານ 6 ໜ່ວຍ ເລກ 1 ຫາ 6\nຕີຕາມລໍາດັບ ນ້ອຍກ່ອນ\nລົງບານ = ຕີຕໍ່ ພາດ = ຕາຂອງບອດ\nໃຜລົງຄົບ 6 ໜ່ວຍກ່ອນຊະນະ\nຊະນະ +5,000 ຫຼຽນ - ແພ້ -5,000 ຫຼຽນ" } },
            { "HOW TO PLAY", new[] { "CÁCH CHƠI", "วิธีเล่น", "ວິທີຫຼິ້ນ" } },
            { "Cue:", new[] { "Cây cơ:", "ไม้คิว:", "ໄມ້ຄິວ:" } },
            { "Choose opponent:", new[] { "Chọn đối thủ:", "เลือกคู่แข่ง:", "ເລືອກຄູ່ແຂ່ງ:" } },
            { "HOW TO PLAY SNOOKER", new[] { "CÁCH CHƠI SNOOKER", "วิธีเล่น SNOOKER", "ວິທີຫຼິ້ນ SNOOKER" } },
            { "Aim", new[] { "Ngắm", "เล็ง", "ເລັງ" } },
            { "Fine Aim", new[] { "Ngắm tinh", "เล็งละเอียด", "ເລັງລະອຽດ" } },
            { "Spin", new[] { "Xoáy", "สปิน", "ໝຸນ" } },
            { "Power", new[] { "Lực", "แรง", "ແຮງ" } },
            { "Pot in Order", new[] { "Đánh theo thứ tự", "แทงตามลำดับ", "ຕີຕາມລໍາດັບ" } },
            { "Win", new[] { "Thắng", "ชนะ", "ຊະນະ" } },
            { "Fouls", new[] { "Lỗi", "ฟาวล์", "ຟາວ" } },
            { "Bots & Practice", new[] { "Bot & Luyện tập", "บอท & ฝึกซ้อม", "ບອດ & ຝຶກຊ້ອມ" } },
            { "Tap or drag a point on the table to aim - the cue points at it. Drag the back of the cue to adjust.", new[] { "Chạm hoặc kéo một điểm trên bàn để ngắm - cây cơ sẽ chỉ vào đó. Kéo đuôi cây cơ để chỉnh.", "แตะหรือลากจุดบนโต๊ะเพื่อเล็ง - ไม้คิวจะชี้ไปที่จุดนั้น ลากท้ายไม้คิวเพื่อปรับ", "ແຕະ ຫຼື ລາກຈຸດເທິງໂຕະເພື່ອເລັງ - ໄມ້ຄິວຈະຊີ້ໄປຈຸດນັ້ນ ລາກທ້າຍໄມ້ຄິວເພື່ອປັບ" } },
            { "Slow drag, or tap the < > buttons to nudge the aim.", new[] { "Kéo chậm, hoặc chạm nút < > để chỉnh ngắm từng chút.", "ลากช้า ๆ หรือแตะปุ่ม < > เพื่อปรับการเล็งทีละนิด", "ລາກຊ້າໆ ຫຼື ແຕະປຸ່ມ < > ເພື່ອປັບການເລັງເທື່ອລະໜ້ອຍ" } },
            { "Tap SPIN, drag the red dot. Top = follow, bottom = draw.", new[] { "Chạm XOÁY, kéo chấm đỏ. Trên = theo, dưới = kéo lùi.", "แตะ สปิน ลากจุดแดง บน = ตาม ล่าง = ดึงกลับ", "ແຕະ ໝຸນ ລາກຈຸດແດງ ເທິງ = ຕາມ ລຸ່ມ = ດຶງກັບ" } },
            { "Drag the vertical power bar on the left (or tap + / -), then press SHOOT on the right.", new[] { "Kéo thanh lực dọc bên trái (hoặc chạm + / -), rồi nhấn ĐÁNH bên phải.", "ลากแถบแรงแนวตั้งด้านซ้าย (หรือแตะ + / -) แล้วกด แทง ด้านขวา", "ລາກແຖບແຮງແນວຕັ້ງດ້ານຊ້າຍ (ຫຼື ແຕະ + / -) ແລ້ວກົດ ຕີ ດ້ານຂວາ" } },
            { "Balls 1 to 6 - always pot the smallest first.", new[] { "Bi 1 đến 6 - luôn đánh bi nhỏ nhất trước.", "ลูก 1 ถึง 6 - แทงลูกเล็กที่สุดก่อนเสมอ", "ບານ 1 ຫາ 6 - ຕີບານນ້ອຍສຸດກ່ອນສະເໝີ" } },
            { "Pot ball 6 to win. Pot a ball = shoot again!", new[] { "Vào bi 6 để thắng. Vào bi = đánh tiếp!", "ลงลูก 6 เพื่อชนะ ลงลูก = แทงต่อ!", "ລົງບານ 6 ເພື່ອຊະນະ ລົງບານ = ຕີຕໍ່!" } },
            { "Wrong ball or cue ball potted: re-spot, turn passes.", new[] { "Đánh sai bi hoặc bi cái vào lỗ: đặt lại bi, mất lượt.", "แทงผิดลูกหรือลูกขาวลงหลุม: วางลูกใหม่ เปลี่ยนตา", "ຕີຜິດບານ ຫຼື ບານຂາວລົງຂຸມ: ວາງບານໃໝ່ ປ່ຽນຕາ" } },
            { "Sok (Easy), Srey (Medium), Ta (Pro) - or a free Practice table.", new[] { "Sok (Dễ), Srey (Trung bình), Ta (Pro) - hoặc bàn Luyện tập miễn phí.", "Sok (ง่าย), Srey (ปานกลาง), Ta (Pro) - หรือโต๊ะฝึกซ้อมฟรี", "Sok (ງ່າຍ), Srey (ປານກາງ), Ta (Pro) - ຫຼື ໂຕະຝຶກຊ້ອມຟຣີ" } },
            { "Follow", new[] { "Theo", "ตาม", "ຕາມ" } },
            { "Draw", new[] { "Kéo lùi", "ดึงกลับ", "ດຶງກັບ" } },
            { "Smallest first", new[] { "Nhỏ trước", "เล็กก่อน", "ນ້ອຍກ່ອນ" } },
            { "Tap PLAY to start", new[] { "Chạm CHƠI để bắt đầu", "แตะ เล่น เพื่อเริ่ม", "ແຕະ ຫຼິ້ນ ເພື່ອເລີ່ມ" } },
            { "Last: You resigned", new[] { "Vừa rồi: Bạn đầu hàng", "ล่าสุด: คุณยอมแพ้", "ຫຼ້າສຸດ: ເຈົ້າຍອມແພ້" } },
            { "will hit ball ", new[] { "sẽ chạm bi ", "จะโดนลูก ", "ຈະຖືກບານ " } },
            { "Too little power - tap + or drag the left power bar", new[] { "Lực quá yếu - chạm + hoặc kéo thanh lực bên trái", "แรงน้อยเกินไป - แตะ + หรือลากแถบแรงด้านซ้าย", "ແຮງໜ້ອຍເກີນໄປ - ແຕະ + ຫຼື ລາກແຖບແຮງດ້ານຊ້າຍ" } },
            { "Slow drag = fine aim", new[] { "Kéo chậm = ngắm tinh", "ลากช้า = เล็งละเอียด", "ລາກຊ້າ = ເລັງລະອຽດ" } },
            { " potted ", new[] { " đã vào bi ", " ลงลูก ", " ລົງບານ " } },
            { " — shoot again", new[] { " — đánh tiếp", " — แทงต่อ", " — ຕີຕໍ່" } },
            { " — shoots again", new[] { " — đánh tiếp", " — แทงต่อ", " — ຕີຕໍ່" } },
            { "Last: ", new[] { "Vừa rồi: ", "ล่าสุด: ", "ຫຼ້າສຸດ: " } },
            { "Foul! Cue ball potted - cue ball re-spotted", new[] { "Lỗi! Bi cái vào lỗ - đặt lại bi cái", "ฟาวล์! ลูกขาวลงหลุม - วางลูกขาวใหม่", "ຟາວ! ບານຂາວລົງຂຸມ - ວາງບານຂາວໃໝ່" } },
            { "Last: Foul — cue ball potted", new[] { "Vừa rồi: Lỗi — bi cái vào lỗ", "ล่าสุด: ฟาวล์ — ลูกขาวลงหลุม", "ຫຼ້າສຸດ: ຟາວ — ບານຂາວລົງຂຸມ" } },
            { "Foul! Ball ", new[] { "Lỗi! Bi ", "ฟาวล์! ลูก ", "ຟາວ! ບານ " } },
            { " is not the target - aim at ball ", new[] { " không phải mục tiêu - hãy ngắm bi ", " ไม่ใช่เป้าหมาย - เล็งลูก ", " ບໍ່ແມ່ນເປົ້າໝາຍ - ເລັງບານ " } },
            { "Last: Foul — wrong ball ", new[] { "Vừa rồi: Lỗi — sai bi ", "ล่าสุด: ฟาวล์ — ผิดลูก ", "ຫຼ້າສຸດ: ຟາວ — ຜິດບານ " } },
            { " missed — shoot again", new[] { " trượt — đánh tiếp", " พลาด — แทงต่อ", " ພາດ — ຕີຕໍ່" } },
            { " missed — turn passes to Bot", new[] { " trượt — chuyển lượt cho Bot", " พลาด — เปลี่ยนตาให้บอท", " ພາດ — ປ່ຽນຕາໃຫ້ບອດ" } },
            { " missed — your turn", new[] { " trượt — lượt của bạn", " พลาด — ตาของคุณ", " ພາດ — ຕາຂອງເຈົ້າ" } },
            { " missed", new[] { " trượt", " พลาด", " ພາດ" } },
            { "Last: You potted 6", new[] { "Vừa rồi: Bạn vào bi 6", "ล่าสุด: คุณลงลูก 6", "ຫຼ້າສຸດ: ເຈົ້າລົງບານ 6" } },
            { "Last: Bot potted 6", new[] { "Vừa rồi: Bot vào bi 6", "ล่าสุด: บอทลงลูก 6", "ຫຼ້າສຸດ: ບອດລົງບານ 6" } },
            { "Table cleared!", new[] { "Đánh hết bi!", "แทงลงครบแล้ว!", "ຕີລົງຄົບແລ້ວ!" } },
            { "You win! You potted all 6 balls", new[] { "Bạn thắng! Bạn vào hết 6 bi", "คุณชนะ! คุณลงครบ 6 ลูก", "ເຈົ້າຊະນະ! ເຈົ້າລົງຄົບ 6 ໜ່ວຍ" } },
            { "Bot wins! Bot potted all 6 balls", new[] { "Bot thắng! Bot vào hết 6 bi", "บอทชนะ! บอทลงครบ 6 ลูก", "ບອດຊະນະ! ບອດລົງຄົບ 6 ໜ່ວຍ" } },
            // v17 format-string entries (added by integrator)
            { "{0}'S TURN", new[] { "LƯỢT CỦA {0}", "ตาของ {0}", "ຕາຂອງ {0}" } },
            { "will hit ball {0}", new[] { "sẽ chạm bi {0}", "จะโดนลูก {0}", "ຈະຖືກບານ {0}" } },
            { "{0} potted {1}", new[] { "{0} đánh vào bi {1}", "{0} แทงลงลูก {1}", "{0} ຕີລົງບານ {1}" } },
            { "Last: {0} potted {1}", new[] { "Vừa rồi: {0} đánh vào bi {1}", "ล่าสุด: {0} แทงลงลูก {1}", "ຫຼ້າສຸດ: {0} ຕີລົງບານ {1}" } },
            { "Foul! Ball {0} is not the target - aim at ball {1}", new[] { "Lỗi! Bi {0} không phải mục tiêu - nhắm bi {1}", "ฟาวล์! ลูก {0} ไม่ใช่เป้าหมาย - เล็งลูก {1}", "ຟາວ! ບານ {0} ບໍ່ແມ່ນເປົ້າໝາຍ - ເລັງບານ {1}" } },
            { "Last: Foul — wrong ball {0}", new[] { "Vừa rồi: Lỗi — sai bi {0}", "ล่าสุด: ฟาวล์ — ผิดลูก {0}", "ຫຼ້າສຸດ: ຟາວ — ຜິດບານ {0}" } },
            { "{0} missed — shoot again", new[] { "{0} đánh trượt — đánh lại", "{0} พลาด — แทงอีกครั้ง", "{0} ພາດ — ຕີອີກຄັ້ງ" } },
            { "{0} missed — {1}", new[] { "{0} đánh trượt — {1}", "{0} พลาด — {1}", "{0} ພາດ — {1}" } },
            { "Last: {0} missed", new[] { "Vừa rồi: {0} đánh trượt", "ล่าสุด: {0} พลาด", "ຫຼ້າສຸດ: {0} ພາດ" } },
            { "turn passes to Bot", new[] { "lượt của Bot", "ตาของบอท", "ຕາຂອງບອດ" } },
            { "your turn", new[] { "lượt của bạn", "ตาของคุณ", "ຕາຂອງເຈົ້າ" } },
            { "New round - {0} leads", new[] { "Vòng mới - {0} đi trước", "รอบใหม่ - {0} นำ", "ຮອບໃໝ່ - {0} ນຳ" } },
            { "W {0} - {1} L - {2} left", new[] { "Thắng {0} - {1} Thua - còn {2} ván", "ชนะ {0} - {1} แพ้ - เหลือ {2} เกม", "ຊະນະ {0} - {1} ແພ້ - ເຫຼືອ {2} ເກມ" } },
            { "SET WON {0}-{1}!", new[] { "THẮNG SET {0}-{1}!", "ชนะเซต {0}-{1}!", "ຊະນະເຊັດ {0}-{1}!" } },
            { "SET LOST {0}-{1}", new[] { "THUA SET {0}-{1}", "แพ้เซต {0}-{1}", "ແພ້ເຊັດ {0}-{1}" } },
            // v18 consent / disclaimer / earn-only strings
            { "Ads and privacy", new[] { "Quảng cáo và quyền riêng tư", "โฆษณาและความเป็นส่วนตัว", "ໂຄສະນາແລະຄວາມເປັນສ່ວນຕົວ" } },
            { "This game shows ads. Are you 18 or older?", new[] { "Trò chơi này hiển thị quảng cáo. Bạn đã đủ 18 tuổi chưa?", "เกมนี้แสดงโฆษณา คุณอายุ 18 ปีขึ้นไปหรือไม่?", "ເກມນີ້ສະແດງໂຄສະນາ ທ່ານອາຍຸ 18 ປີຂຶ້ນໄປບໍ່?" } },
            { "I am 18 or older", new[] { "Tôi đã đủ 18 tuổi", "ฉันอายุ 18 ปีขึ้นไป", "ຂ້ອຍອາຍຸ 18 ປີຂຶ້ນໄປ" } },
            { "I am under 18", new[] { "Tôi chưa đủ 18 tuổi", "ฉันอายุต่ำกว่า 18 ปี", "ຂ້ອຍອາຍຸຕໍ່າກວ່າ 18 ປີ" } },
            { "Allow personalised ads? Personalised ads use your advertising ID. Contextual ads do not. You can change this in Settings.", new[] { "Cho phép quảng cáo cá nhân hoá? Quảng cáo cá nhân hoá dùng mã quảng cáo của bạn. Quảng cáo theo ngữ cảnh thì không. Bạn có thể thay đổi trong Cài đặt.", "อนุญาตโฆษณาเฉพาะบุคคลหรือไม่? โฆษณาเฉพาะบุคคลใช้รหัสโฆษณาของคุณ โฆษณาตามบริบทไม่ใช้ คุณสามารถเปลี่ยนได้ในการตั้งค่า", "ອະນຸຍາດໂຄສະນາສ່ວນບຸກຄົນບໍ່? ໂຄສະນາສ່ວນບຸກຄົນໃຊ້ລະຫັດໂຄສະນາຂອງທ່ານ ໂຄສະນາຕາມບໍລິບົດບໍ່ໃຊ້ ທ່ານປ່ຽນໄດ້ໃນການຕັ້ງຄ່າ" } },
            { "Allow personalised ads", new[] { "Cho phép quảng cáo cá nhân hoá", "อนุญาตโฆษณาเฉพาะบุคคล", "ອະນຸຍາດໂຄສະນາສ່ວນບຸກຄົນ" } },
            { "Contextual ads only", new[] { "Chỉ quảng cáo theo ngữ cảnh", "โฆษณาตามบริบทเท่านั้น", "ໂຄສະນາຕາມບໍລິບົດເທົ່ານັ້ນ" } },
            { "Ads will not be personalised.", new[] { "Quảng cáo sẽ không được cá nhân hoá.", "โฆษณาจะไม่เป็นแบบเฉพาะบุคคล", "ໂຄສະນາຈະບໍ່ເປັນສ່ວນບຸກຄົນ" } },
            { "Continue", new[] { "Tiếp tục", "ดำเนินการต่อ", "ສືບຕໍ່" } },
            { "Personalised ads", new[] { "Quảng cáo cá nhân hoá", "โฆษณาเฉพาะบุคคล", "ໂຄສະນາສ່ວນບຸກຄົນ" } },
            { "Personalised", new[] { "Cá nhân hoá", "เฉพาะบุคคล", "ສ່ວນບຸກຄົນ" } },
            { "Contextual", new[] { "Theo ngữ cảnh", "ตามบริบท", "ຕາມບໍລິບົດ" } },
            { "Virtual coins only. Coins have no real-money value and cannot be exchanged.", new[] { "Chỉ là xu ảo. Xu không có giá trị tiền thật và không thể quy đổi.", "เหรียญเสมือนเท่านั้น เหรียญไม่มีมูลค่าเป็นเงินจริงและแลกเปลี่ยนไม่ได้", "ຫຼຽນສະເໝືອນເທົ່ານັ້ນ ຫຼຽນບໍ່ມີມູນຄ່າເປັນເງິນແທ້ ແລະແລກປ່ຽນບໍ່ໄດ້" } },
            { "Coins are earned free: play, check in, watch ads, invite friends.", new[] { "Xu kiếm miễn phí: chơi, điểm danh, xem quảng cáo, mời bạn bè.", "เหรียญหาได้ฟรี: เล่น เช็กอิน ดูโฆษณา ชวนเพื่อน", "ຫຼຽນຫາໄດ້ຟຣີ: ຫຼິ້ນ ເຊັກອິນ ເບິ່ງໂຄສະນາ ເຊີນໝູ່" } },
            { "SET DRAW {0}-{1}", new[] { "HÒA SET {0}-{1}", "เสมอเซต {0}-{1}", "ສະເໝີເຊັດ {0}-{1}" } },
        };
    }
}
