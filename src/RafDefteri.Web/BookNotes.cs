// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.Contracts;

namespace RafDefteri.Web;

public sealed record VolumePage(BookDetailDto Book, IReadOnlyList<CopyStatusDto> Copies, IReadOnlyList<BookSummaryDto> Related);

public static class BookNotes
{
    private sealed record Note(string Turkish, string English, string? Theme = null)
    {
        public string Text(bool english) => english ? English : Turkish;
    }

    private static readonly Dictionary<(string, string), Note> Books = new()
    {
        [("Suç ve Ceza", "Fyodor Dostoyevski")] = new(
            "Petersburg’da parasız bir öğrenci olan Raskolnikov, bazı insanların yasaları çiğneme hakkı olduğuna inanır. İşlediği cinayetten sonra bir dedektifin soruları ve Sonya’nın yakınlığı bu inancı sarsar.",
            "Raskolnikov, a penniless student in St Petersburg, believes that exceptional people can break the law. After a murder, a detective’s questions and Sonya’s friendship put his theory to the test.", "guilt"),
        [("1984", "George Orwell")] = new(
            "Winston Smith’in işi, eski gazete haberlerini Parti’nin bugünkü sözlerine uydurmaktır. Bir gün saklı bir köşede kendi hatırladıklarını yazmaya başlar.",
            "Winston Smith rewrites old newspapers to match the Party’s latest claims. In a corner of his flat, he begins to write down what he remembers for himself.", "control"),
        [("Hayvan Çiftliği", "George Orwell")] = new(
            "Bir çiftliğin hayvanları, emeklerinin karşılığını kendileri almak için çiftçiyi kovar. Ahır duvarındaki ortak kuralların geceleri değiştiğini ilk kim fark edecektir?",
            "The animals drive out the farmer so they can enjoy the fruits of their own labour. Who will be first to notice that the rules on the barn wall keep changing overnight?", "control"),
        [("Cesur Yeni Dünya", "Aldous Huxley")] = new(
            "İnsanların laboratuvarda üretildiği Dünya Devleti’nde herkes kendi konumunu sevmeyi öğrenir. Bu düzenin dışında büyüyen John, Londra’ya geldiğinde mutluluğun bedeliyle karşılaşır.",
            "In the World State, people are grown in laboratories and taught to love their allotted place. John, raised outside the system, arrives in London and discovers the cost of its happiness.", "control"),
        [("Fahrenheit 451", "Ray Bradbury")] = new(
            "Guy Montag, evlerde saklanan kitapları yakmakla görevli bir itfaiyecidir. Genç komşusuyla çıktığı akşam yürüyüşleri, onu bir kitabı gizlice eve getirmeye sürükler.",
            "Guy Montag is a fireman paid to burn hidden books. Evening walks with a young neighbour lead him to smuggle a book into his own home.", "control"),
        [("Biz", "Yevgeni Zamyatin")] = new(
            "Cam duvarlar ardında yaşayan D-503, kusursuz devletini başka dünyalara tanıtmak için günlük tutar. I-330 ile tanışınca yazdıklarına hesaplayamadığı duygular karışır.",
            "Behind glass walls, D-503 keeps a journal to introduce his perfect state to other worlds. After he meets I-330, feelings he cannot calculate begin to slip into his account.", "control"),
        [("Otomatik Portakal", "Anthony Burgess")] = new(
            "Çetesinin başında şiddet dolu geceler geçiren Alex, cezaevinden erken çıkmak için deneysel bir tedaviyi kabul eder. Tedavi, iyiliği seçebilmenin ne anlama geldiğini tartışmaya açar.",
            "Alex, a gang leader with a taste for violence, volunteers for an experimental treatment in exchange for early release. The experiment raises a question about what it means to choose to do good.", "control"),
        [("Körlük", "José Saramago")] = new(
            "Trafik ışığında bekleyen bir sürücünün gördüğü her şey beyaza döner. Körlük kente yayıldıkça karantinaya alınan küçük bir grubun hayatı, hâlâ görebilen bir kadına bağlanır.",
            "At a traffic light, a driver’s world turns white. As blindness spreads through the city, a small group in quarantine comes to depend on one woman who can still see.", "plague"),
        [("Dava", "Franz Kafka")] = new(
            "Josef K. bir sabah tutuklandığını öğrenir, ama kimse ona suçunu söylemez. Gündelik işi sürerken mahkemenin izini çatı katlarında ve dar koridorlarda arar.",
            "Josef K. is arrested one morning without being told the charge. Still free to go to work, he searches for the court in attics and narrow corridors.", "guilt"),
        [("Dönüşüm", "Franz Kafka")] = new(
            "Gregor Samsa bir sabah dev bir böceğe dönüşmüş olarak uyanır. İlk kaygısı işe yetişmektir. Kapısı kapalı kaldıkça ailesindeki yeri de değişir.",
            "Gregor Samsa wakes as a giant insect. His first worry is getting to work on time. As his bedroom door stays shut, his place in the family begins to change.", "alienation"),
        [("Şato", "Franz Kafka")] = new(
            "Karlı bir köye gelen kadastrocu K., kendisini çağırdığına inandığı şatoya ulaşmaya çalışır. Her aracı, görevi hakkında başka bir şey söyler.",
            "K., a surveyor arriving in a snowy village, tries to reach the castle he believes has summoned him. Each intermediary offers a different account of his assignment.", "alienation"),
        [("Yabancı", "Albert Camus")] = new(
            "Annesinin cenazesinden sonra gündelik hayatına dönen Meursault, güneşin kavurduğu bir kumsalda cinayet işler. Mahkeme, onun nasıl yas tuttuğuyla da ilgilenir.",
            "Back in his daily routine after his mother’s funeral, Meursault kills a man on a sunlit beach. At his trial, the way he grieved also comes under scrutiny.", "guilt"),
        [("Veba", "Albert Camus")] = new(
            "Oran sokaklarında önce ölü fareler görülür. Kentin kapıları salgın yüzünden kapanınca Doktor Rieux ve komşuları, aylar sürecek bir dayanışmanın yükünü paylaşır.",
            "Dead rats appear in the streets of Oran. When an epidemic seals the city gates, Dr Rieux and his neighbours share the strain of keeping one another alive for months.", "plague"),
        [("Karamazov Kardeşler", "Fyodor Dostoyevski")] = new(
            "Karamazov kardeşler babalarıyla para, aşk ve inanç yüzünden çatışır. Bir cinayet, üç kardeşin de kendi sorumluluğuyla yüzleşmesine yol açar.",
            "The Karamazov brothers clash with their father over money, love and faith. A murder forces each of the three to consider his own share of responsibility.", "guilt"),
        [("Yeraltından Notlar", "Fyodor Dostoyevski")] = new(
            "Emekli bir memur Petersburg’daki odasından hayalî okurlarına seslenir. Eski bir okul yemeğini ve Liza ile karşılaşmasını anlatırken kendi savunmasını durmadan bozar.",
            "A retired clerk addresses imaginary readers from his room in St Petersburg. Recalling a school reunion and his meeting with Liza, he repeatedly undermines his own defence.", "alienation"),
        [("Kumarbaz", "Fyodor Dostoyevski")] = new(
            "Genç öğretmen Aleksey, Polina’nın isteğiyle rulet masasına oturur. Bir kaplıca kasabasında miras bekleyen ailenin hesabı, büyükannenin ansızın gelişiyle altüst olur.",
            "Alexei, a young tutor, goes to the roulette table at Polina’s request. In a spa town, a family waiting for an inheritance is stunned by the arrival of the very grandmother they expected to bury.", "obsession"),
        [("Savaş ve Barış", "Lev Tolstoy")] = new(
            "Napolyon’un ordusu Rusya’ya ilerlerken Nataşa, Andrey ve Piyer’in yolları balo salonlarından cepheye uzanır. Savaş, ailelerin geleceğe dair planlarını her gün yeniden kurar.",
            "As Napoleon advances into Russia, the paths of Natasha, Andrei and Pierre lead from ballrooms to battlefields. War continually redraws their families’ plans for the future.", "history"),
        [("Anna Karenina", "Lev Tolstoy")] = new(
            "Anna’nın Vronski ile ilişkisi Petersburg sosyetesinde yankı bulurken Levin kırda bir aile kurmaya çalışır. İki hikâye, sevgiyle toplumun beklentileri arasındaki mesafeyi ölçer.",
            "Anna’s affair with Vronsky unsettles St Petersburg society while Levin tries to build a family in the countryside. Their stories trace the distance between private love and public expectations.", "love"),
        [("İnsan Ne İle Yaşar?", "Lev Tolstoy")] = new(
            "Bir ayakkabıcı, soğukta bulduğu yabancıyı evine alır. Dükkâna gelen müşteriler, bu sessiz çırağın insan yaşamına ilişkin üç sorunun cevabını bulmasına yardım eder.",
            "A shoemaker takes in a stranger he finds out in the cold. Visitors to the workshop help the quiet apprentice answer three questions about what sustains human life.", "meaning"),
        [("İvan İlyiç'in Ölümü", "Lev Tolstoy")] = new(
            "Yargıç İvan İlyiç, özenle döşediği evinde giderek ağırlaşan bir hastalıkla baş başa kalır. Çevresindekilerin nezaket dolu suskunluğu içinde yaşadığı hayatı tartar.",
            "Judge Ivan Ilyich faces a worsening illness in the home he has so carefully furnished. Amid the polite evasions of those around him, he takes stock of the life he has led.", "meaning"),
        [("Sefiller", "Victor Hugo")] = new(
            "Eski mahkûm Jean Valjean kendisine ikinci bir hayat kurar ve küçük Cosette’i himayesine alır. Müfettiş Javert’in takibi onları Paris sokaklarına ve barikatlara kadar götürür.",
            "Former convict Jean Valjean builds a second life and takes young Cosette into his care. Inspector Javert’s pursuit follows them through the streets and barricades of Paris.", "justice"),
        [("İki Şehrin Hikâyesi", "Charles Dickens")] = new(
            "Bastille’de yıllarca tutsak kalan Doktor Manette kızıyla yeniden buluşur. Fransız Devrimi yaklaşırken aileyi Londra ile Paris arasında eski bir hesap beklemektedir.",
            "Dr Manette is reunited with his daughter after years in the Bastille. As revolution approaches, an old grievance follows the family between London and Paris.", "history"),
        [("Monte Kristo Kontu", "Alexandre Dumas")] = new(
            "Düğün arifesinde iftiraya uğrayan denizci Edmond Dantès, bir ada hapishanesinde gizli bir hazinenin yerini öğrenir. Yıllar sonra yeni bir adla eski dostlarının arasına döner.",
            "Falsely accused on the eve of his wedding, sailor Edmond Dantès learns of a hidden treasure in an island prison. Years later he returns to his former circle under a new name.", "justice"),
        [("Don Kişot", "Miguel de Cervantes")] = new(
            "Şövalye romanlarına tutkun bir taşralı, Don Kişot adını alıp adalet dağıtmak üzere yola çıkar. Sancho Panza ile aynı manzaraya bakıp bambaşka maceralar görürler.",
            "A country gentleman devoted to tales of chivalry takes the name Don Quixote and sets out to right wrongs. He and Sancho Panza see very different adventures in the same landscape.", "journey"),
        [("Frankenstein", "Mary Shelley")] = new(
            "Victor Frankenstein laboratuvarında can verdiği varlıktan korkup kaçar. Yalnız bırakılan yaratık konuşmayı öğrenince yaratıcısından kendisini dinlemesini ister.",
            "Victor Frankenstein flees in terror from the being he brings to life. Left alone, the creature learns to speak and asks its maker to hear its story.", "gothic"),
        [("Dracula", "Bram Stoker")] = new(
            "Jonathan Harker, bir ev satışını tamamlamak üzere Kont Dracula’nın şatosuna gider. Mektuplar, günlükler ve gemi kayıtları, Transilvanya’dan İngiltere’ye uzanan tehdidi adım adım açığa çıkarır.",
            "Jonathan Harker visits Count Dracula’s castle to complete a property sale. Letters, diaries and a ship’s log piece together the journey of a menace from Transylvania to England.", "gothic"),
        [("Dune", "Frank Herbert")] = new(
            "Atreides ailesi, yıldızlararası yolculuğu mümkün kılan baharatın tek kaynağı Arrakis’i yönetmeye gönderilir. Genç Paul, bir ihanetin ardından çölde hayatta kalmayı Fremenlerden öğrenir.",
            "House Atreides takes charge of Arrakis, the only source of the spice that makes interstellar travel possible. After a betrayal, young Paul learns to survive in the desert among the Fremen.", "space"),
        [("Vakıf", "Isaac Asimov")] = new(
            "Hari Seldon, Galaktik İmparatorluk’un çöküşünü matematikle öngörür. Galaksinin kıyısında bir araya gelen bilim insanları, karanlık çağları kısaltacak bir planın ilk adımını atar.",
            "Hari Seldon uses mathematics to predict the fall of the Galactic Empire. At the edge of the galaxy, a community of scientists begins a plan to shorten the coming dark age.", "space"),
        [("Ben, Robot", "Isaac Asimov")] = new(
            "Robot psikoloğu Susan Calvin, kariyerinin dönüm noktalarını bir muhabire anlatır. Dokuz öyküde robotların uyması gereken üç yalın kural beklenmedik sonuçlar doğurur.",
            "Robopsychologist Susan Calvin recalls turning points in her career for a reporter. Across nine stories, three simple laws governing robots produce unexpected results.", "space"),
        [("2001: Bir Uzay Destanı", "Arthur C. Clarke")] = new(
            "Ay’da toprağın altına gömülü siyah bir taş bulunur. Discovery gemisi dış gezegenlere ilerlerken mürettebat, gemiyi yöneten HAL 9000’in kararlarını sorgulamaya başlar.",
            "A black monolith is uncovered beneath the Moon’s surface. As Discovery travels towards the outer planets, its crew begins to question the decisions of HAL 9000, the computer in charge.", "space"),
        [("Solaris", "Stanisław Lem")] = new(
            "Psikolog Kris Kelvin, Solaris’in canlı okyanusunu inceleyen istasyona varır. Geçmişinden birinin karşısına çıkmasıyla araştırmacıların aslında neyi gözlemlediği belirsizleşir.",
            "Psychologist Kris Kelvin arrives at a station studying the living ocean of Solaris. When someone from his past appears, it becomes unclear just who is observing whom.", "space"),
        [("Mülksüzler", "Ursula K. Le Guin")] = new(
            "Fizikçi Shevek, anarşist bir toplumun kurulduğu Anarres’ten zengin komşu gezegen Urras’a gider. Zaman üzerine çalışmasını herkese açmak isterken iki dünyanın da sınırlarını keşfeder.",
            "Physicist Shevek leaves the anarchist society of Anarres for its wealthy neighbour Urras. His wish to share his work on time reveals the limits of both worlds.", "space"),
        [("Karanlığın Sol Eli", "Ursula K. Le Guin")] = new(
            "Elçi Genly Ai, sakinlerinin sabit bir cinsiyeti olmadığı buz gezegeni Gethen’e gelir. Bir siyasetçiyle giriştiği zorlu yolculukta kendi önyargılarını fark eder.",
            "Envoy Genly Ai arrives on the frozen world of Gethen, whose inhabitants have no fixed gender. A difficult crossing with a local politician brings his own assumptions into focus.", "space"),
        [("Otostopçunun Galaksi Rehberi", "Douglas Adams")] = new(
            "Arthur Dent evinin yıkılmasını önlemeye çalışırken Dünya’nın da aynı tehlikeyle karşı karşıya olduğunu öğrenir. Arkadaşı Ford’un elinde bir havlu ve oldukça tuhaf bir gezi rehberi vardır.",
            "While trying to save his house from demolition, Arthur Dent learns that Earth faces the same fate. His friend Ford has a towel and a decidedly unusual travel guide.", "space"),
        [("Mezbaha Beş", "Kurt Vonnegut")] = new(
            "Billy Pilgrim kendi hayatının farklı anları arasında savrulur. Dresden bombardımanını yaşamış bir savaş esirinin anıları, uzak bir gezegende geçirdiği günlere karışır.",
            "Billy Pilgrim drifts between moments of his own life. Memories of surviving the bombing of Dresden as a prisoner of war mingle with days spent on a distant planet.", "history"),
        [("Gülün Adı", "Umberto Eco")] = new(
            "Bir İtalyan manastırında genç bir keşiş ölü bulunur. Baskerville’li William ve çırağı Adso, el yazmalarının ve yasaklı bir kütüphanenin izini sürer.",
            "A young monk is found dead at an Italian abbey. William of Baskerville and his novice Adso follow a trail of manuscripts into a forbidden library.", "mystery"),
        [("Usta ile Margarita", "Mihail Bulgakov")] = new(
            "Woland ve tuhaf maiyeti Moskova’da ortalığı birbirine katar. Margarita, Pontius Pilatus üzerine bir roman yazan kayıp sevgilisini bulmak için sıra dışı bir teklifi kabul eder.",
            "Woland and his strange entourage turn Moscow upside down. Margarita accepts an extraordinary offer in the hope of finding her missing lover, the author of a novel about Pontius Pilate.", "mystery"),
        [("Yüzyıllık Yalnızlık", "Gabriel García Márquez")] = new(
            "Buendía ailesi ormanın ortasında Macondo’yu kurar. Kuşaklar boyunca aynı isimler, aşklar ve hatalar tekrarlanırken kasabaya savaş, demiryolu ve yıllar süren bir yağmur gelir.",
            "The Buendías found Macondo in the wilderness. Names, loves and mistakes recur across generations as war, the railway and years of rain reach the town.", "family"),
        [("Fareler ve İnsanlar", "John Steinbeck")] = new(
            "Kaliforniya’da çiftlikten çiftliğe dolaşan George ile Lennie, bir gün kendi topraklarında çalışmayı düşler. Yeni işlerinde ettikleri dostluklar ve karşılaştıkları düşmanlıklar bu düşü sınar.",
            "George and Lennie travel between California ranches, dreaming of farming their own land. Friendships and hostilities at their new job test how close they can come to that dream.", "poverty"),
        [("Gazap Üzümleri", "John Steinbeck")] = new(
            "Topraklarını kaybeden Joad ailesi, ikinci el bir kamyonla Oklahoma’dan Kaliforniya’ya doğru yola çıkar. Yolda karşılaştıkları ailelerin elinde de aynı iş ilanı vardır.",
            "After losing their farm, the Joads set off from Oklahoma for California in a second-hand truck. Family after family along the road carries the same promise of work.", "poverty"),
        [("Martin Eden", "Jack London")] = new(
            "Denizci Martin, Ruth’un evindeki kitaplarla tanışınca yazar olmaya karar verir. Geçimini sağlamak için çalışırken gecelerini okuyarak ve dergilere öyküler göndererek geçirir.",
            "A sailor named Martin decides to become a writer after discovering the books in Ruth’s home. He works to support himself and spends his nights reading and sending stories to magazines.", "poverty"),
        [("Beyaz Diş", "Jack London")] = new(
            "Kuzey’in sert doğasında büyüyen bir kurt köpeği, insanların dünyasına adım atar. Beyaz Diş, farklı sahiplerin yanında korkuyu, itaati ve güvenmeyi öğrenir.",
            "A wolfdog born in the harsh North enters the world of humans. A succession of owners teaches White Fang about fear, obedience and trust.", "journey"),
        [("Satranç", "Stefan Zweig")] = new(
            "Buenos Aires’e giden bir gemide dünya satranç şampiyonuna beklenmedik bir rakip çıkar. Dr. B.’nin tahtaya hâkimiyetinin ardında, tecritte geçirdiği ayların hikâyesi vardır.",
            "On a ship bound for Buenos Aires, the world chess champion finds an unexpected rival. Behind Dr B.’s command of the board lies the story of months spent in solitary confinement.", "obsession"),
        [("Bilinmeyen Bir Kadının Mektubu", "Stefan Zweig")] = new(
            "Ünlü bir yazar doğum gününde imzasız bir mektup alır. Mektubu kaleme alan kadın, çocukluğundan beri kesişen hayatlarını yazarın hiç görmediği bir açıdan anlatır.",
            "A famous writer receives an unsigned letter on his birthday. Its author recounts the times their lives have crossed since her childhood, from a perspective he has never seen.", "love"),
        [("Siddhartha", "Hermann Hesse")] = new(
            "Genç Siddhartha, dostu Govinda ile birlikte ailesinin evinden ayrılır. Çilecilerin, tüccarların ve bir kayıkçının yanında geçirdiği yıllarda kendi yolunu arar.",
            "Young Siddhartha leaves his family home with his friend Govinda. Years among ascetics, merchants and a ferryman shape his search for a path of his own.", "meaning"),
        [("Bozkırkurdu", "Hermann Hesse")] = new(
            "Harry Haller kendini ikiye bölünmüş hisseder. Bir gece tanıştığı Hermine ona dans etmeyi öğretir ve şehrin alışılmadık yüzüne açılan bir kapı aralar.",
            "Harry Haller feels divided against himself. One evening he meets Hermine, who teaches him to dance and opens a door into an unfamiliar side of the city.", "alienation"),
        [("Şeker Portakalı", "José Mauro de Vasconcelos")] = new(
            "Beş yaşındaki Zezé, geçim sıkıntısı içindeki ailesiyle yeni bir eve taşınır. Bahçedeki küçük portakal ağacına anlattığı sırları günün birinde başka bir dostuyla da paylaşır.",
            "Five-year-old Zezé moves house with his struggling family. The secrets he tells a little orange tree in the garden eventually find another listener.", "family"),
        [("Tutunamayanlar", "Oğuz Atay")] = new(
            "Turgut Özben, arkadaşı Selim Işık’ın ölümünden sonra onu tanıyan insanlarla konuşur. Mektuplar, şarkılar ve oyunlar arasında Selim’i ararken kendi düzenli hayatı çözülmeye başlar.",
            "After Selim Işık’s death, his friend Turgut Özben seeks out those who knew him. As he pieces Selim together through letters, songs and games, his own orderly life begins to unravel.", "alienation"),
        [("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar")] = new(
            "Hayri İrdal’ın saat merakı, Halit Ayarcı ile tanışınca beklenmedik bir mesleğe dönüşür. Bütün memleketin saatlerini ayarlayacak enstitünün kuruluşunu İrdal’ın anılarından okuruz.",
            "Hayri İrdal’s fascination with clocks becomes an unlikely career when he meets Halit Ayarcı. His memoir recalls the founding of an institute charged with setting every clock in the country.", "control"),
        [("Aylak Adam", "Yusuf Atılgan")] = new(
            "C. İstanbul’un sokaklarında, sinemalarında ve pastanelerinde kendisini anlayacak birini arar. Dört mevsim boyunca karşılaştığı kadınlar ve çocukluk anıları bu arayışın yönünü değiştirir.",
            "C. searches Istanbul’s streets, cinemas and cafés for someone who might understand him. Over four seasons, encounters with women and memories of childhood change the course of his search.", "alienation"),
    };

    private static readonly Dictionary<string, Note> Authors = new()
    {
        ["Fyodor Dostoyevski"] = new(
            "Rus romancı Dostoyevski (1821–1881), Petersburg’un dar odalarında geçen hikâyelerinde suç, vicdan ve özgür irade üzerine çatışan sesleri bir araya getirdi.",
            "Russian novelist Dostoevsky (1821–1881) brought conflicting voices on guilt, conscience and free will into the cramped rooms of St Petersburg."),
        ["George Orwell"] = new(
            "George Orwell (1903–1950), İngiliz yazar Eric Arthur Blair’in kalem adıdır. İspanya İç Savaşı deneyimlerini Katalonya’ya Selam’da anlattı.",
            "George Orwell (1903–1950) was the pen name of English writer Eric Arthur Blair. He recounted his experiences in the Spanish Civil War in Homage to Catalonia."),
        ["Aldous Huxley"] = new(
            "İngiliz romancı ve denemeci Huxley (1894–1963), bilimsel ilerlemenin gündelik alışkanlıkları ve bireysel özgürlüğü nasıl değiştirdiğini araştırdı.",
            "English novelist and essayist Huxley (1894–1963) explored how scientific progress reshapes daily habits and individual freedom."),
        ["Ray Bradbury"] = new(
            "Amerikalı yazar Bradbury (1920–2012), Mars Yıllıkları’nda uzay yolculuğunu küçük kasabalara ve çocukluğa dair anılarla buluşturdu.",
            "American writer Bradbury (1920–2012) wove memories of childhood and small towns into space travel in The Martian Chronicles."),
        ["Yevgeni Zamyatin"] = new(
            "Rus yazar ve gemi mühendisi Zamyatin (1884–1937), İngiltere’de buzkıran yapımında çalıştı. Biz, ilk kez 1924’te İngilizce yayımlandı.",
            "Russian writer and naval engineer Zamyatin (1884–1937) worked on icebreakers in England. We first appeared in English in 1924."),
        ["Anthony Burgess"] = new(
            "İngiliz romancı ve besteci Burgess (1917–1993), dil oyunlarına düşkündü. Otomatik Portakal için Rusçadan beslenen bir gençlik argosu tasarladı.",
            "English novelist and composer Burgess (1917–1993) delighted in wordplay. He devised a youth slang drawing on Russian for A Clockwork Orange."),
        ["José Saramago"] = new(
            "Portekizli romancı Saramago (1922–2010), konuşmaları ve anlatıcı sesini uzun cümlelerde buluşturdu. 1998’de Nobel Edebiyat Ödülü’nü aldı.",
            "Portuguese novelist Saramago (1922–2010) blended dialogue and narration in long, flowing sentences. He received the Nobel Prize in Literature in 1998."),
        ["Franz Kafka"] = new(
            "Prag’da yaşayan ve Almanca yazan Kafka (1883–1924), iş kazaları sigortası alanında çalıştı. Romanlarının çoğunu ölümünden sonra dostu Max Brod yayımladı.",
            "Kafka (1883–1924) lived in Prague, wrote in German and worked in accident insurance. His friend Max Brod published most of his novels after his death."),
        ["Albert Camus"] = new(
            "Cezayir’de doğan Fransız yazar ve gazeteci Camus (1913–1960), insanın anlam arayışını roman ve denemelerinde ele aldı. 1957’de Nobel Edebiyat Ödülü’nü kazandı.",
            "Born in Algeria, French writer and journalist Camus (1913–1960) explored the search for meaning in fiction and essays. He won the Nobel Prize in Literature in 1957."),
        ["Lev Tolstoy"] = new(
            "Rus yazar Tolstoy (1828–1910), geniş aile anlatılarından kısa ahlak öykülerine uzanan eserler verdi. Yasnaya Polyana’daki çiftliğinde köy çocukları için okul açtı.",
            "Russian writer Tolstoy (1828–1910) wrote family epics and short moral tales. He opened a school for village children on his estate at Yasnaya Polyana."),
        ["Victor Hugo"] = new(
            "Fransız şair, oyun yazarı ve romancı Hugo (1802–1885), Romantizm akımının öncülerindendi. Siyasi sürgün yıllarının önemli bir bölümünü Guernsey’de geçirdi.",
            "French poet, playwright and novelist Hugo (1802–1885) was a leader of Romanticism. He spent much of his political exile on Guernsey."),
        ["Charles Dickens"] = new(
            "İngiliz romancı Dickens (1812–1870), eserlerinin çoğunu bölümler hâlinde yayımladı. Londra sokaklarını ve yoksul çocukların hayatlarını unutulmaz karakterlerle anlattı.",
            "English novelist Dickens (1812–1870) published most of his fiction in instalments. His characters brought London’s streets and the lives of poor children into focus."),
        ["Alexandre Dumas"] = new(
            "Fransız yazar Dumas (1802–1870), Üç Silahşörler ve Monte Kristo Kontu gibi tarihî maceralarında gazetelerde yayımlanan tefrika biçimini ustalıkla kullandı.",
            "French writer Dumas (1802–1870) mastered newspaper serial fiction with historical adventures including The Three Musketeers and The Count of Monte Cristo."),
        ["Miguel de Cervantes"] = new(
            "İspanyol yazar Cervantes (1547–1616), askerlik ve esaret yıllarının ardından oyunlar ve öyküler yazdı. Don Kişot’un iki bölümü on yıl arayla yayımlandı.",
            "Spanish writer Cervantes (1547–1616) wrote plays and stories after years as a soldier and captive. The two parts of Don Quixote appeared a decade apart."),
        ["Mary Shelley"] = new(
            "İngiliz yazar Mary Shelley (1797–1851), Frankenstein’a Cenevre Gölü kıyısındaki bir hayalet öyküsü yarışması sırasında başladı. Son İnsan’da bir salgını konu aldı.",
            "English writer Mary Shelley (1797–1851) began Frankenstein during a ghost story challenge by Lake Geneva. Her later novel The Last Man imagines a pandemic."),
        ["Bram Stoker"] = new(
            "Dublin doğumlu Stoker (1847–1912), Londra’daki Lyceum Tiyatrosu’nu yönetti. Dracula’yı kaleme alırken seyahat kitaplarından ve halk anlatılarından yararlandı.",
            "Dublin-born Stoker (1847–1912) managed London’s Lyceum Theatre. He drew on travel writing and folklore while researching Dracula."),
        ["Frank Herbert"] = new(
            "Amerikalı gazeteci ve romancı Herbert (1920–1986), Oregon’daki kumullar üzerine yaptığı araştırmadan yola çıkarak Dune’un çöl ekolojisini geliştirdi.",
            "American journalist and novelist Herbert (1920–1986) developed the desert ecology of Dune from research on sand dunes in Oregon."),
        ["Isaac Asimov"] = new(
            "Biyokimya eğitimi alan Amerikalı yazar Asimov (1920–1992), bilimkurgu öykülerinin yanında geniş bir okur kitlesine yönelik bilim kitapları yazdı.",
            "American author Asimov (1920–1992) trained as a biochemist. Alongside his science fiction, he wrote extensively about science for general readers."),
        ["Arthur C. Clarke"] = new(
            "İngiliz bilimkurgu yazarı Clarke (1917–2008), haberleşme uyduları üzerine erken çalışmalarıyla da tanınır. 2001’i yönetmen Stanley Kubrick ile birlikte geliştirdi.",
            "British science fiction writer Clarke (1917–2008) also wrote early work on communications satellites. He developed 2001 with director Stanley Kubrick."),
        ["Stanisław Lem"] = new(
            "Polonyalı yazar Lem (1921–2006), bilimkurguyu insan bilgisinin sınırlarını sınamak için kullandı. Siberiad’da aynı sorulara mizahla yaklaştı.",
            "Polish writer Lem (1921–2006) used science fiction to test the limits of human knowledge. In The Cyberiad, he approached similar questions through comedy."),
        ["Ursula K. Le Guin"] = new(
            "Amerikalı yazar Le Guin (1929–2018), farklı akrabalık biçimleri, diller ve siyasal düzenler hayal etti. Yerdeniz kitaplarında adların ve sözcüklerin gücünü araştırdı.",
            "American writer Le Guin (1929–2018) imagined alternative forms of kinship, language and government. Her Earthsea books explore the power of names and words."),
        ["Douglas Adams"] = new(
            "İngiliz mizah yazarı Adams (1952–2001), Otostopçunun Galaksi Rehberi’ni önce BBC için bir radyo dizisi olarak yazdı.",
            "English humorist Adams (1952–2001) first wrote The Hitchhiker’s Guide to the Galaxy as a radio series for the BBC."),
        ["Kurt Vonnegut"] = new(
            "Amerikalı yazar Vonnegut (1922–2007), savaş esiriyken Dresden bombardımanına tanık oldu. Romanlarında bu deneyimi kara mizah ve bilimkurguyla işledi.",
            "American writer Vonnegut (1922–2007) witnessed the bombing of Dresden as a prisoner of war. He drew on this experience in fiction blending dark humour and science fiction."),
        ["Umberto Eco"] = new(
            "İtalyan göstergebilimci ve Orta Çağ uzmanı Eco (1932–2016), ilk romanı Gülün Adı’nda metinlerin nasıl yorumlandığına dair çalışmalarını bir cinayet soruşturmasına taşıdı.",
            "Italian scholar of signs and medieval culture Eco (1932–2016) turned his work on interpretation into a murder investigation in his first novel, The Name of the Rose."),
        ["Mihail Bulgakov"] = new(
            "Kiev doğumlu Bulgakov (1891–1940), hekimlikten yazarlığa geçti. Moskova’daki tiyatro çevresini ve Sovyet bürokrasisini keskin bir mizahla anlattı.",
            "Born in Kyiv, Bulgakov (1891–1940) moved from medicine to writing. His sharp satire drew on Moscow’s theatre world and Soviet bureaucracy."),
        ["Gabriel García Márquez"] = new(
            "Kolombiyalı gazeteci ve romancı García Márquez (1927–2014), Karayip kıyısındaki çocukluk anılarından Macondo’yu yarattı. 1982’de Nobel Edebiyat Ödülü’nü aldı.",
            "Colombian journalist and novelist García Márquez (1927–2014) drew on childhood memories of the Caribbean coast to create Macondo. He received the Nobel Prize in Literature in 1982."),
        ["John Steinbeck"] = new(
            "Amerikalı yazar Steinbeck (1902–1968), büyüdüğü Kaliforniya’daki tarım işçilerini ve göçmen aileleri anlattı. 1962’de Nobel Edebiyat Ödülü’nü kazandı.",
            "American writer Steinbeck (1902–1968) chronicled farm workers and migrant families in his native California. He won the Nobel Prize in Literature in 1962."),
        ["Jack London"] = new(
            "Amerikalı yazar Jack London (1876–1916), denizcilik yaptığı ve Klondike’ta altın aradığı yıllardan birçok roman ve öyküsüne malzeme çıkardı.",
            "American writer Jack London (1876–1916) drew on his years at sea and his search for gold in the Klondike for many stories and novels."),
        ["Stefan Zweig"] = new(
            "Viyanalı yazar Zweig (1881–1942), kısa romanlarında kişilerin sakladıkları tutkuları izledi. Dünün Dünyası adlı anılarında savaş öncesi Avrupa’yı anlattı.",
            "Viennese writer Zweig (1881–1942) traced hidden passions in his novellas. His memoir The World of Yesterday recalls Europe before the world wars."),
        ["Hermann Hesse"] = new(
            "Almanya doğumlu İsviçreli yazar Hesse (1877–1962), romanlarında bireyin kendini tanıma çabasını izledi. 1946’da Nobel Edebiyat Ödülü’nü aldı.",
            "German-born Swiss writer Hesse (1877–1962) followed the individual search for self-knowledge in his novels. He received the Nobel Prize in Literature in 1946."),
        ["José Mauro de Vasconcelos"] = new(
            "Brezilyalı yazar Vasconcelos (1920–1984), kendi çocukluğundan izler taşıyan Zezé’nin hikâyesini Güneşi Uyandıralım’da sürdürdü.",
            "Brazilian author Vasconcelos (1920–1984) drew on his childhood to create Zezé, whose story continues in Let’s Wake the Sun."),
        ["Oğuz Atay"] = new(
            "İnşaat mühendisi ve yazar Oğuz Atay (1934–1977), romanlarında iç konuşmaları, parodileri ve oyunları yan yana getirdi. Korkuyu Beklerken’de öykülerini topladı.",
            "Civil engineer and writer Oğuz Atay (1934–1977) mixed interior monologue, parody and drama in his novels. He gathered his stories in Waiting for the Fear."),
        ["Ahmet Hamdi Tanpınar"] = new(
            "Şair, romancı ve edebiyat tarihçisi Tanpınar (1901–1962), Huzur ve Beş Şehir gibi eserlerinde zaman, müzik ve şehir belleği arasındaki bağları araştırdı.",
            "Poet, novelist and literary historian Tanpınar (1901–1962) explored time, music and urban memory in works such as A Mind at Peace and Five Cities."),
        ["Yusuf Atılgan"] = new(
            "Manisa doğumlu Yusuf Atılgan (1921–1989), Aylak Adam ve Anayurt Oteli’nde yalnızlık ve gündelik alışkanlıklar üzerinden karakterlerinin iç dünyasını açtı.",
            "Born in Manisa, Yusuf Atılgan (1921–1989) used solitude and daily routines to reveal his characters’ inner lives in Aylak Adam and Motherland Hotel."),
    };

    public static string? Summary(string title, string author, bool english) =>
        Books.GetValueOrDefault((title.Trim(), author.Trim()))?.Text(english);

    public static string? Biography(string author, bool english) =>
        Authors.GetValueOrDefault(author.Trim())?.Text(english);

    public static IReadOnlyList<BookSummaryDto> Related(BookDetailDto book, IEnumerable<BookSummaryDto> candidates)
    {
        var authors = book.Yazarlar.Select(a => a.YazarId).ToHashSet();
        var theme = Books.GetValueOrDefault((book.Baslik, book.Yazarlar.FirstOrDefault()?.AdSoyad ?? ""))?.Theme;
        int Score(BookSummaryDto other)
        {
            var score = other.Yazarlar.Any(a => authors.Contains(a.YazarId)) ? 4 : 0;
            if (theme != null && Books.GetValueOrDefault((other.Baslik, other.Yazarlar.FirstOrDefault()?.AdSoyad ?? ""))?.Theme == theme)
                score += 3;
            if (book.Konu != null && book.Konu == other.Konu) score += 2;
            return score;
        }

        return candidates.Where(b => b.Aktif && b.KitapId != book.KitapId)
            .Select(b => (Book: b, Score: Score(b))).Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score).ThenByDescending(item => item.Book.RaftakiNusha > 0)
            .Take(5).Select(item => item.Book).ToList();
    }
}
