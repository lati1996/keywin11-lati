using System.Globalization;
using System.Text;

namespace KeyWin11Lati.Core.Prediction;

public enum SuggestionLanguageMode
{
    Bilingual = 0,
    Vietnamese = 1,
    English = 2
}

public enum WordLanguage
{
    English = 0,
    Vietnamese = 1
}

public sealed record LexiconEntry(
    string Word,
    string AsciiKey,
    WordLanguage Language,
    int Weight);

/// <summary>
/// Offline bilingual English + Vietnamese lexicon, Telex/diacritic normalizer,
/// and contextual next-word bigram tables.
/// </summary>
public static class BilingualLexicon
{
    public static IReadOnlyList<LexiconEntry> Entries { get; } = BuildEntries();

    private static readonly HashSet<string> VietnameseWordSet = Entries
        .Where(e => e.Language == WordLanguage.Vietnamese)
        .Select(e => e.Word)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<char, LexiconEntry[]> EntriesByFirstAsciiChar { get; } = Entries
        .Where(e => e.AsciiKey.Length > 0)
        .GroupBy(e => e.AsciiKey[0])
        .ToDictionary(g => g.Key, g => g.ToArray());

    public static IReadOnlyDictionary<string, string[]> NextWordBigrams { get; } = BuildBigrams();

    public static IReadOnlyList<string> DefaultStartersBilingual { get; } =
        ["xin", "tôi", "không", "hello", "thank", "please"];

    public static IReadOnlyList<string> DefaultStartersVietnamese { get; } =
        ["xin", "tôi", "mình", "không", "được", "cảm"];

    public static IReadOnlyList<string> DefaultStartersEnglish { get; } =
        ["hello", "thanks", "please", "the", "this", "what"];

    public static string FoldToAsciiLower(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
        {
            if (c is 'đ' or 'Đ')
            {
                sb.Append('d');
                continue;
            }

            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (c is >= 'A' and <= 'Z')
            {
                sb.Append((char)(c + 32));
            }
            else if (c is >= 'a' and <= 'z')
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Converts common Vietnamese Telex sequences (dd->d, aa->a, aw->a, ee->e, oo->o, ow->o, uw->u)
    /// into their plain ASCII skeleton so Telex typists still receive accurate Vietnamese suggestions.
    /// </summary>
    public static string NormalizeTelexToAscii(string rawAsciiLower)
    {
        if (string.IsNullOrEmpty(rawAsciiLower))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(rawAsciiLower.Length);
        int i = 0;
        while (i < rawAsciiLower.Length)
        {
            char c = rawAsciiLower[i];
            if (i + 1 < rawAsciiLower.Length)
            {
                char next = rawAsciiLower[i + 1];
                if ((c == 'd' && next == 'd') ||
                    (c == 'a' && (next == 'a' || next == 'w')) ||
                    (c == 'e' && next == 'e') ||
                    (c == 'o' && (next == 'o' || next == 'w')) ||
                    (c == 'u' && next == 'w'))
                {
                    sb.Append(c);
                    i += 2;
                    continue;
                }
            }

            sb.Append(c);
            i++;
        }

        // Strip trailing tone letter when word already has a vowel (e.g., "tiengs" -> "tieng", "duocj" -> "duoc")
        if (sb.Length >= 3)
        {
            char last = sb[^1];
            if (last is 's' or 'f' or 'r' or 'x' or 'j')
            {
                string withoutTone = sb.ToString(0, sb.Length - 1);
                if (ContainsVowel(withoutTone))
                {
                    return withoutTone;
                }
            }
        }

        return sb.ToString();
    }

    private static bool ContainsVowel(string s)
    {
        foreach (char c in s)
        {
            if (c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y')
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsLikelyVietnamese(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return false;
        }

        foreach (char c in word)
        {
            if (c > 127)
            {
                return true;
            }
        }

        return VietnameseWordSet.Contains(word);
    }

    private static IReadOnlyList<LexiconEntry> BuildEntries()
    {
        var list = new List<LexiconEntry>(1400);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddWords(string rawList, WordLanguage lang, int baseWeight)
        {
            var words = rawList.Split([' ', '\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
            int total = words.Length;
            for (int i = 0; i < total; i++)
            {
                string w = words[i].Trim();
                if (w.Length < 2)
                {
                    continue;
                }

                string key = $"{(int)lang}:{w}";
                if (!seen.Add(key))
                {
                    continue;
                }

                string ascii = FoldToAsciiLower(w);
                if (ascii.Length < 2)
                {
                    continue;
                }

                // Earlier words in each tier carry slightly higher frequency weight.
                int rankBonus = (int)((1.0 - (double)i / Math.Max(1, total)) * 28.0);
                list.Add(new LexiconEntry(w, ascii, lang, baseWeight + rankBonus));
            }
        }

        // --- VIETNAMESE TIER 1 (Core high-frequency words & diacritic variants) ---
        AddWords("""
            tôi bạn mình anh chị em chúng ta họ nó đây đó này kia
            không có được là của và trong cho với từ đến về trên dưới trước sau giữa ngoài
            cũng đã đang sẽ vẫn còn lại rất quá lắm nhiều ít hơn nhất đều chỉ mới vừa
            nhưng hoặc nếu thì vì nên mà để khi lúc nơi sao đâu nào gì ai mấy bao nhiêu
            xin chào cảm ơn lỗi phép vui lòng chúc mừng tạm biệt hẹn gặp
            bạn bàn bản bán ban bắn bận bận rộn
            máy may mây mày mảy
            tính tình tỉnh tinh tĩnh tin tín tìm tím
            làm lâm lắm lầm lạm tạm tâm tầm tám năm nằm nấm nắm nam
            việc viết việt viện viên viền
            tiếng tiền tiên tiến tiệm
            người ngươi ngựa nước ngược
            hôm hòm hồm ngày ngay ngáy mai mãi mái mới mời
            thời thói thơi gian giận giản gần gũi
            công cộng cống cồng cùng cung cứng
            ứng ưng dụng đúng dừng dùng dung dũng
            phần phân phấn mềm mệnh mạnh màn mạn mặn hình hành hẳn
            cài cái cải cãi đặt đất đắt đầu đấu đâu đau đào đảo
            thiết thiện bị bí bì biến biển biên
            sửa sữa xưa xua kiểm kiềm kiếm tra trà trả chạy cháy thử thư thứ
            xong sống sông chưa chửa chứa chừa
            giúp giục hỗ hồ hổ trợ trở trò chờ chợ
            mở mờ mỡ mớ đóng động đồng dòng đông
            lưu lựu xóa xoa gửi gũi nhận nhân nhẫn nhanh nhánh nhành
            trượt trước trưa nhập nhấp nhịp gợi gọi giới ý
            liên liền liệt quan quản quán quân quận
            kích kịch kích thước thương thường thướng
            chiều chiêu chiếu cao cáo cào rộng rồng rỗng
            trái trải phải phai lên lền xuống xuồng
            bàn phím phím phim phìm
            ổn ồn ôn ơn tốt tối tới tôi tội đẹp dẹp
            khó kho khỏ dễ dể dế sai sài sải
            bật bất tắt tất thêm thềm bớt bọt đổi đôi đội đòi
            chuyển chuyện chuyên kéo kèo keo thả tha thà
            chạm châm chậm nhấn nhận giữ giũ gửi
            xem xém đọc độc đốc nói nội nổi nghe nghề nghệ
            biết biển biến hiểu hiếu nghĩ nghỉ nghi thấy thay thầy
            muốn mượn cần cân cấn cản phải phai thể thế thề thẻ
            học hỏi hộc chơi chới trời đi dì dĩ về vẽ vé ăn ân ấn uống ngủ ngu ngụ
            yêu yếu thích thịt thịch vui vùi buồn buôn khỏe khoe mệt mết
            nhà nhã nhạ trường trưởng thương lớp lợp bài bãi bại tập tạp sách sạch
            tiền tiện tiên hàng hạng hãng mua mùa múa bán bạn bản giá giả già gia
            ảnh ánh anh nhạc nhạt nhắc phim phím mạng mang mảng mạnh
            trình trịnh duyệt tuyệt vời vơi với
            tài tại tai tải khoản khoảng khoang mật mất mát khẩu khâu
            đăng đắng đang đặng đàng xuất suất xuôi cập cặp cấp nhật nhất nhạt
            phiên phiền phiến bản ban hệ hè hẹ thống thông thùng
            khởi khơi khói động đồng đông
            """, WordLanguage.Vietnamese, 100);

        // --- VIETNAMESE TIER 2 (Common daily, tech, work, conversational words) ---
        AddWords("""
            sáng trưa chiều tối đêm khuya tuần tháng năm nay qua kia
            hiện tại tương lai quá khứ bây giờ luôn ngay lập tức
            chắc chắn rõ ràng chính xác hoàn toàn trực tiếp tự động thủ công
            bình thường đặc biệt quan trọng cần thiết hợp lý đơn giản phức tạp
            nhanh chóng chậm rãi nhẹ nhàng cẩn thận thoải mái tiện lợi hữu ích
            tuyệt đối tương đối tạm thời lâu dài liên tục thường xuyên hiếm khi
            cửa sổ thanh công cụ nút bấm danh sách bảng chọn mục menu
            thư mục tệp tin tài liệu hình ảnh âm thanh dữ liệu bộ nhớ
            kết nối không dây chuột chạm cảm ứng con trỏ tiêu đề nội dung
            văn bản ký tự dòng chữ đoạn câu từ vựng chính tả ngữ pháp
            tìm kiếm thay thế sao chép cắt dán hoàn tác làm lại chọn tất cả
            phóng to thu nhỏ xoay ngang dọc toàn màn hình thu gọn đóng lại
            hiển thị ẩn đi nổi lên chìm xuống gắn đáy tự do di chuyển
            giao diện chủ đề tối sáng màu sắc độ mờ phông chữ cỡ chữ
            bảo mật quyền quản trị chứng chỉ cài đặt gỡ bỏ nâng cấp khởi động lại
            dự án mã nguồn biên dịch chạy thử lỗi nhỏ cải thiện tối ưu
            báo cáo kế hoạch lịch hẹn cuộc họp nhóm bạn bè gia đình đồng nghiệp
            khách hàng đối tác sản phẩm dịch vụ chất lượng hiệu suất tốc độ
            thành phố đường phố quận huyện tỉnh thành quốc gia thế giới
            thời tiết nắng mưa gió lạnh nóng mát mẻ không khí
            sức khỏe bệnh viện thuốc men thể thao du lịch nghỉ ngơi
            món ăn cơm phở bún bánh cà phê trà sữa nước lọc
            điện thoại máy tính bảng đồng hồ tai nghe loa sạc pin
            ô tô xe máy xe đạp máy bay tàu hỏa nhà ga sân bay
            cảm giác suy nghĩ ý kiến đề xuất giải pháp vấn đề nguyên nhân kết quả
            """, WordLanguage.Vietnamese, 78);

        // --- ENGLISH TIER 1 (Most frequent everyday & Windows/dev words) ---
        AddWords("""
            the be to of and in that have it for not on with he as you do at
            this but his by from they we say her she or an will my one all would
            there their what so up out if about who get which go me when make can
            like time no just him know take people into year your good some could
            them see other than then now look only come its over think also back
            after use two how our work first well way even new want because any
            these give day most us
            hello hi hey thanks thank please sorry welcome okay yes yeah nope sure
            great awesome nice cool fine good morning afternoon evening night
            today tomorrow yesterday now later soon always never sometimes often
            here where why when how what which whose whom
            need help check send find open close save edit delete copy paste undo redo
            start stop run build test fix debug install update upgrade download upload
            search select click tap press hold drag drop resize move scroll swipe
            type text word line file folder path link page site email message chat
            window screen display monitor width height size scale layout theme dark light
            keyboard mouse touch tablet laptop desktop device system settings options
            windows chrome edge code studio terminal powershell github commit push pull
            project app program software version release error bug issue feature
            """, WordLanguage.English, 100);

        // --- ENGLISH TIER 2 (Common general vocabulary) ---
        AddWords("""
            able about above accept account across action activity actually add address
            admin advance advice after again against age agency agent agree ahead allow
            almost alone along already although always among amount analysis animal another
            answer anyone anything appear apply approach area argue arm around arrive art
            article artist assume attack attention attorney audience author authority
            available avoid away baby back bad bag ball bank bar base basic basis beat
            beautiful become bed before begin behavior behind believe benefit best better
            between beyond big bill billion bit black blood blue board body book born both
            box boy break bring brother budget build building business busy buy call camera
            campaign cancel candidate capital car card care career carry case catch cause
            cell center central century certain certainly chair challenge chance change
            character charge check child choice choose church citizen city civil claim class
            clear clearly close coach cold collection college color combine come commercial
            common community company compare computer concern condition conference confirm
            connect consider consumer contain continue control cost could country couple
            course court cover create crime cultural culture cup current custom customer cut
            daily damage dance danger dark data database date daughter dead deal death
            debate decade decide decision deep defense degree delay deliver demand describe
            design desire detail detect determine develop development device difference
            different difficult digital dinner direct direction director discover discuss
            discussion disease display distance distribute doctor document dog door double
            down draw dream drive drop drug during each early earth east easy eat economic
            economy edge education effect effective effort eight either election else email
            employee empty enable end energy enjoy enough enter entire environment equal
            error escape especially establish estate estimate evening event ever every
            everyone everything evidence exact exactly examine example exceed excellent
            except exchange excite executive exercise exist expect experience expert explain
            export express extend extra eye face fact factor fail fair fall false family
            famous far fast father fear feature federal feel feeling few field fight figure
            fill film final finally finance financial find fine finger finish fire firm
            first fish five fix flat flight floor flow flower fly focus follow food foot
            football force foreign forget form formal format former forward found four free
            freedom fresh friend from front fruit full fully fun function fund funny future
            gain game garden gas gate gather general generally generate generation get girl
            give glad glass global goal god gold good government grant grass great green
            ground group grow growth guard guess guest guide gun guy habit hair half hall
            hand handle hang happen happy hard hardly hate have head health hear heart heat
            heavy height hello help helpful her here herself hide high highlight highly hill
            him himself hire his history hit hold hole holiday home honest honey honor hope
            horse hospital hot hotel hour house however huge human hundred hungry hunt hurry
            hurt husband idea ideal identify ignore ill illegal image imagine immediate
            immediately impact implement imply import important impossible improve include
            including income increase indeed independent index indicate individual industry
            influence info information initial input inside insist inspect install instance
            instead institution instruction instrument insurance integrate intend intense
            interest internal international internet interview into introduce invest
            investigate involve iron island issue item its itself jacket job join joint
            journal journey joy judge jump junior just justice keep key keyboard kick kid
            kill kind king kitchen knee knife knock know knowledge label labor lack lady
            lake land landscape language large largely last late later latest laugh launch
            law lawyer lay layer lead leader leading leaf league learn least leather leave
            lecture left leg legal legend length less lesson let letter level liberal
            library license lie life lift light like likely limit limited line link lion
            lip list listen literally literature little live living load loan local locate
            location lock log logic long look loop loose lose loss lot loud love lovely low
            lower luck lucky lunch machine mad magazine magic mail main mainly maintain
            major majority make male mall man manage management manager manner many map
            march margin mark market marriage marry mask mass master match material math
            matter maximum may maybe mayor meal mean meaning meanwhile measure meat
            mechanism media medical medicine medium meet meeting member memory mental
            mention menu mere merely merge merit mess message metal meter method middle
            might mild military milk million mind mine mineral minimal minimum minister
            minor minority minute miracle mirror miss mission mistake mix mixture mobile
            mode model moderate modern modest modify module mom moment money monitor month
            mood moon moral more moreover morning mortgage most mostly mother motion
            motor mount mountain mouse mouth move movement movie much multiple murder
            muscle museum music musical must mutual myself mystery myth nail name narrow
            nation national native natural nature near nearby nearly neat necessary neck
            need negative negotiate neighbor neither nerve nervous net network neutral
            never nevertheless new newly news newspaper next nice night nine nobody nod
            noise none noon normal normally north nose not note nothing notice notion novel
            now nowhere nuclear number numerous nurse nut object objective obligation
            observe obtain obvious obviously occasion occur ocean odd odds off offense
            offer office officer official often oil okay old olive olympic once one ongoing
            onion online only onto open opening operate operation operator opinion opponent
            opportunity oppose opposite option orange order ordinary organic organization
            organize origin original other otherwise ought our ourselves out outcome
            outdoor outer outline output outside overall overcome overlook own owner pace
            pack package page pain painful paint painter painting pair palace pale palm pan
            panel panic paper parent park parking part participant participate particular
            particularly partly partner party pass passage passenger passion past patch
            path patient pattern pause pay payment peace peak peer penalty people pepper
            per perceive percentage perception perfect perfectly perform performance
            perhaps period permanent permission permit person personal personality
            personally perspective persuade pet phase phenomenon philosophy phone photo
            photograph phrase physical piano pick picture pie piece pig pile pilot pin pine
            pink pipe pitch place plain plan plane planet planning plant plastic plate
            platform play player please pleasure plenty plot plus pocket poem poet poetry
            point pole police policy political politician politics poll pollution pool poor
            pop popular population porch port portion portrait pose position positive
            possess possibility possible possibly post pot potato potential potentially
            pound pour poverty powder power powerful practical practice praise pray prayer
            predict prefer preference pregnant prepare presence present presentation
            preserve president press pressure pretend pretty prevent previous previously
            price pride priest primarily primary prime principal principle print prior
            priority prison prisoner privacy private prize probably problem procedure
            proceed process produce producer product production profession professional
            professor profile profit program progress project promise promote prompt proof
            proper properly property proportion proposal propose prospect protect
            protection protein protest proud prove provide provider province provision
            psychological public publication publicly publish pull pump punch punish
            purchase pure purple purpose pursue push put qualify quality quarter queen
            question quick quickly quiet quietly quit quite quote race racial radical radio
            rail rain raise range rank rapid rapidly rare rarely rate rather rating ratio
            raw reach react reaction read reader reading ready real reality realize really
            reason reasonable recall receive recent recently recipe recognition recognize
            recommend record recover recovery recruit red reduce refer reference reflect
            reform refuse regard regarding regime region regional register regular
            regularly regulate regulation reinforce reject relate relation relationship
            relative relatively relax release relevant relief religion religious rely
            remain remaining remarkable remember remind remote remove render repair repeat
            replace reply report represent representative republic reputation request
            require requirement rescue research researcher resemble reservation reserve
            resident resist resistance resolution resolve resort resource respect respond
            response responsibility responsible rest restaurant restore restrict result
            retain retire retirement return reveal revenue reverse review revolution rhythm
            rice rich rid ride rifle right ring rise risk river road rock role roll romantic
            roof room root rope rose rough roughly round route routine row rub rubber rule
            run running rural rush sad safe safety sake salad salary sale sales salt same
            sample sanction sand satellite satisfaction satisfy sauce save saving say scale
            scandal scared scenario scene schedule scheme scholar scholarship school
            science scientific scientist scope score scream screen script sea search season
            seat second secret secretary section sector secure security see seed seek seem
            segment seize select selection self sell senate senator send senior sense
            sensitive sentence separate sequence series serious seriously serve service
            session set setting settle settlement seven several severe sex sexual shade
            shadow shake shall shape share sharp she sheet shelf shell shelter shift shine
            ship shirt shit shock shoe shoot shooting shop shopping shore short shortly
            shot should shoulder shout show shower shrug shut sick side sigh sight sign
            signal signature significance significant significantly silence silent silver
            similar similarly simple simply sin since sing singer single sink sir sister
            sit site situation six size ski skill skin sky slave sleep slice slide slight
            slightly slip slow slowly small smart smell smile smoke smooth snap snow so
            soccer social society soft software soil solar soldier solid solution solve
            some somebody somehow someone something sometimes somewhat somewhere son song
            soon sophisticated sorry sort soul sound soup source south southern space
            spanish speak speaker special specialist species specific specifically speech
            speed spend spending spin spirit spiritual split spokesman sponsor sport spot
            spread spring square squeeze stability stable staff stage stair stake stand
            standard standing star stare start state statement station statistics status
            stay steady steal steel step stick still stir stock stomach stone stop storage
            store storm story straight strange stranger strategic strategy stream street
            strength strengthen stress stretch strike string strip stroke strong strongly
            structure struggle student studio study stuff stupid style subject submit
            subsequent substance substantial succeed success successful successfully such
            sudden suddenly sue suffer sufficient sugar suggest suggestion suit summer
            summit sun super supply support supporter suppose supposed supreme sure surely
            surface surgery surprise surprised surprising surprisingly surround survey
            survival survive survivor suspect sustain swear sweep sweet swim swing switch
            symbol symptom system table tablespoon tactic tail take tale talent talk tall
            tank tap tape target task taste tax taxpayer tea teach teacher teaching team
            tear teaspoon technical technique technology teen teenager telephone telescope
            television tell temperature temporary ten tend tendency tennis tension tent
            term terms terrible territory terror terrorism terrorist test testify testimony
            testing text than thank thanks that theater their them theme themselves then
            theory therapy there therefore these they thick thin thing think thinking third
            thirty this those though thought thousand threat threaten three throat through
            throughout throw thus ticket tie tight time tiny tip tire tired tissue title to
            tobacco today toe together tomato tomorrow tone tongue tonight too tool tooth
            top topic toss total totally touch tough tour tourist tournament toward towards
            tower town toy trace track trade tradition traditional traffic tragedy trail
            train training transfer transform transformation transition translate
            transportation trap trash travel treat treatment treaty tree tremendous trend
            trial tribe trick trip troop trouble truck true truly trust truth try tube
            tunnel turn twelve twenty twice twin two type typical typically ugly ultimate
            ultimately unable uncle under undergo understand understanding unfortunately
            uniform union unique unit united universal universe university unknown unless
            unlike unlikely until unusual up upon upper urban urge us use used useful user
            usual usually utility vacation valley valuable value variable variation variety
            various vary vast vegetable vehicle venture version versus very vessel veteran
            via victim victory video view viewer village violate violation violence violent
            virtually virtue virus visible vision visit visitor visual vital voice volume
            volunteer vote voter vulnerable wage wait wake walk wall wander want war warm
            warn warning wash waste watch water wave way weak wealth wealthy weapon wear
            weather wedding week weekend weekly weigh weight welcome welfare well west
            western wet whale what whatever wheel when whenever where whereas whether
            which while whisper white who whole whom whose why wide widely widespread wife
            wild will willing win wind window wine wing winner winter wipe wire wisdom wise
            wish with withdraw within without witness woman wonder wonderful wood wooden
            word work worker working works workshop world worried worry worth would wound
            wrap write writer writing wrong yard yeah year yell yellow yes yesterday yet
            yield you young your yours yourself youth zone
            """, WordLanguage.English, 64);

        return list;
    }

    private static IReadOnlyDictionary<string, string[]> BuildBigrams() =>
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // Vietnamese conversational & productivity bigrams
            ["xin"] = ["chào", "lỗi", "cảm", "vui", "phép"],
            ["cảm"] = ["ơn", "giác", "thấy", "ứng"],
            ["tôi"] = ["muốn", "cần", "đang", "không", "có", "thấy"],
            ["mình"] = ["muốn", "cần", "đang", "không", "có", "thấy"],
            ["bạn"] = ["có", "muốn", "đang", "cần", "ơi", "bè"],
            ["không"] = ["có", "được", "biết", "phải", "thể", "sao"],
            ["có"] = ["thể", "không", "nhiều", "một", "gì", "sẵn"],
            ["được"] = ["rồi", "không", "chưa", "nhiều", "việc"],
            ["bàn"] = ["phím", "làm", "giao", "tính"],
            ["tiếng"] = ["việt", "anh", "nói"],
            ["việt"] = ["nam", "hóa", "ngữ"],
            ["máy"] = ["tính", "chủ", "ảnh", "bay"],
            ["màn"] = ["hình", "chính"],
            ["ứng"] = ["dụng", "viên"],
            ["cài"] = ["đặt", "lại", "thêm"],
            ["thiết"] = ["bị", "lập", "kế"],
            ["công"] = ["việc", "ty", "cụ", "nghệ"],
            ["hôm"] = ["nay", "qua", "kia"],
            ["ngày"] = ["mai", "nay", "hôm", "mới"],
            ["thời"] = ["gian", "tiết", "điểm"],
            ["tìm"] = ["kiếm", "thấy", "hiểu"],
            ["kiểm"] = ["tra", "soát", "thử"],
            ["chạy"] = ["thử", "lại", "được", "ngay"],
            ["chiều"] = ["cao", "rộng", "nay", "dài"],
            ["kích"] = ["thước", "hoạt"],
            ["gợi"] = ["ý", "nhắc"],
            ["liên"] = ["quan", "hệ", "tục"],
            ["tự"] = ["động", "do", "nhiên"],
            ["rất"] = ["tốt", "nhiều", "vui", "đẹp", "ổn"],
            ["đang"] = ["làm", "chạy", "dùng", "tìm", "mở"],
            ["làm"] = ["việc", "gì", "sao", "cho", "lại"],
            ["giúp"] = ["tôi", "mình", "đỡ", "bạn"],
            ["trượt"] = ["để", "nhập", "ngang"],
            ["khởi"] = ["động", "chạy"],
            ["hệ"] = ["thống", "điều"],
            ["giao"] = ["diện", "tiếp", "hàng"],
            ["phần"] = ["mềm", "cứng", "này"],

            // English conversational & productivity bigrams
            ["hello"] = ["world", "everyone", "there", "friend"],
            ["thank"] = ["you", "so", "goodness"],
            ["thanks"] = ["so", "for", "a", "again"],
            ["good"] = ["morning", "afternoon", "evening", "night", "job", "luck"],
            ["please"] = ["help", "check", "send", "let", "wait", "try"],
            ["how"] = ["are", "to", "much", "many", "about", "long"],
            ["what"] = ["is", "are", "do", "about", "happened", "time"],
            ["where"] = ["is", "are", "can", "do"],
            ["can"] = ["you", "we", "i", "be", "help"],
            ["could"] = ["you", "we", "be", "please"],
            ["would"] = ["you", "like", "be", "love"],
            ["will"] = ["be", "do", "have", "check", "send"],
            ["i"] = ["am", "have", "want", "need", "think", "will"],
            ["you"] = ["are", "can", "have", "want", "need", "know"],
            ["we"] = ["are", "can", "have", "need", "should", "will"],
            ["this"] = ["is", "one", "project", "feature", "issue", "file"],
            ["that"] = ["is", "was", "would", "looks", "works"],
            ["let"] = ["me", "us", "know"],
            ["looking"] = ["forward", "for", "good"],
            ["see"] = ["you", "the", "if", "how"],
            ["make"] = ["sure", "it", "this", "sense"],
            ["need"] = ["to", "help", "more", "this"],
            ["want"] = ["to", "more", "this"],
            ["working"] = ["on", "well", "great", "now"],
            ["going"] = ["to", "well", "on"],
            ["check"] = ["this", "the", "out", "if"]
        };
}
