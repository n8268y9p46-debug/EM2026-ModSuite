import os, json
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageOps

RAW3 = r'.\assets\sponsors_raw3'
OUT_DIR = r'.\assets\sponsors_png'
CFG_PATH = r'.\config\custom_sponsors.json'
CONTACT3 = r'.\assets\sponsors_contact_sheet_batch3.png'

os.makedirs(OUT_DIR, exist_ok=True)

# 69 new sponsors: (id, name, nick, country, tier, type, zh_desc, en_desc, logo_spec)
BATCH3 = [
    # --- A. CYBERSECURITY INDEPENDENT CATEGORY (17 new + 4 vanilla = 21 total!) ---
    ('custom_bitdefender', 'Bitdefender', 'Bitdefender', 'Romania', 'S', 'Security',
     'Bitdefender（比特梵德）是源自罗马尼亚的全球顶级终端安全与反恶意软件巨头，常年领跑 AV-TEST 与 AV-Comparatives 评测并向多家国际厂商授权核心引擎。',
     'Bitdefender is a world-leading Romanian cybersecurity giant renowned for top-ranked anti-malware engines and global enterprise protection.',
     ('icon_word', 'bitdefender', 'Bitdefender')),
    ('custom_eset', 'ESET', 'ESET', 'Slovakia', 'S', 'Security',
     'ESET（NOD32）是斯洛伐克老牌网络安全领导者，以极低资源占用、深厚威胁研究积淀与高检出率闻名全球电竞与极客圈。',
     'ESET (NOD32) is a renowned Slovakian cybersecurity leader famed for lightweight performance and deep threat intelligence.',
     ('icon_word', 'eset', 'ESET')),
    ('custom_norton', 'Norton', 'Norton', 'United States', 'A', 'Security',
     'Norton（诺顿）是 Gen Digital 旗下历史最悠久的消费级网络安全品牌之一，在欧美拥有极高大众知名度与 A 级赞助实力。',
     'Norton is one of the most iconic consumer cybersecurity brands worldwide, offering strong A-tier mainstream sponsorship reach.',
     ('icon_word', 'norton', 'Norton')),
    ('custom_mcafee', 'McAfee', 'McAfee', 'United States', 'A', 'Security',
     'McAfee（迈克菲）是国际知名的终端安全与身份防护巨头，长期与各大 PC 硬件制造商深度合作，商业资源雄厚。',
     'McAfee is a globally recognized endpoint security and identity protection leader with extensive PC OEM partnerships.',
     ('icon_word', 'mcafee', 'McAfee')),
    ('custom_avast', 'Avast', 'Avast', 'Czech Republic', 'A', 'Security',
     'Avast 是起源于捷克的全球装机量领先反病毒安全软件品牌，覆盖全球数亿桌面与移动端游戏玩家。',
     'Avast is a globally popular Czech cybersecurity brand protecting hundreds of millions of PC and mobile gamers worldwide.',
     ('icon_word', 'avast', 'Avast')),
    ('custom_trendmicro', 'Trend Micro', 'Trend Micro', 'Japan', 'A', 'Security',
     'Trend Micro（趋势科技）是日美跨国企业级网络安全与云安全领军巨头，在亚太及全球商业市场拥有深厚根基。',
     'Trend Micro is a global enterprise and cloud cybersecurity powerhouse headquartered in Tokyo with deep APAC and global reach.',
     ('icon_word', 'trendmicro', 'Trend Micro')),
    ('custom_sophos', 'Sophos', 'Sophos', 'United Kingdom', 'A', 'Security',
     'Sophos（索福斯）是英国标志性企业级终端安全与下一代防火墙品牌，以专业防御能力与欧洲市场口碑著称。',
     'Sophos is a flagship UK enterprise endpoint and network security leader trusted by organizations worldwide.',
     ('icon_word', 'sophos', 'Sophos')),
    ('custom_malwarebytes', 'Malwarebytes', 'Malwarebytes', 'United States', 'B', 'Security',
     'Malwarebytes 以高效清除恶意软件、木马与广告程序闻名全球 PC 玩家社区，是兼具口碑与专业度的安全品牌。',
     'Malwarebytes is a trusted US anti-malware specialist beloved by PC gamers for fast remediation and real-time defense.',
     ('icon_word', 'malwarebytes', 'Malwarebytes')),
    ('custom_fsecure', 'F-Secure', 'F-Secure', 'Finland', 'B', 'Security',
     'F-Secure 是芬兰老牌北欧互联网安全与隐私防护厂商，在北欧及欧洲 CS 赛区拥有极佳品牌亲和力。',
     'F-Secure is a respected Finnish consumer cybersecurity brand with deep roots across Nordic and European gaming markets.',
     ('icon_word', 'fsecure', 'F-Secure')),
    ('custom_drweb', 'Dr.Web', 'Dr.Web', 'Russia', 'B', 'Security',
     'Dr.Web（大蜘蛛）是俄罗斯老牌独立反病毒软件厂商，拥有自主杀毒引擎与数十年安全研究历史，在东欧赛区极具辨识度。',
     'Dr.Web is a veteran independent anti-virus vendor with decades of proprietary threat research and strong CIS recognition.',
     ('icon_word', 'drweb', 'Dr.Web')),
    ('custom_gdata', 'G DATA', 'G DATA', 'Germany', 'B', 'Security',
     'G DATA 是德国历史最悠久的反病毒安全厂商，以严谨的德国数据隐私标准与双引擎查杀闻名欧洲市场。',
     'G DATA is Germany\'s pioneering cybersecurity firm renowned for strict European privacy standards and dual-engine protection.',
     ('icon_word', 'gdata', 'G DATA')),
    ('custom_ahnlab', 'AhnLab', 'AhnLab', 'South Korea', 'B', 'Security',
     'AhnLab（安博士）是韩国最具代表性的国民级网络安全公司，长期深耕东亚安全防护与电竞生态。',
     'AhnLab is South Korea\'s premier cybersecurity company, delivering strong Asian brand presence and B-tier backing.',
     ('icon_word', 'ahnlab', 'AhnLab')),
    ('custom_huorong', 'Huorong', '火绒安全', 'China', 'B', 'Security',
     '火绒安全（Huorong）是中国深受硬核玩家与极客信赖的轻量化终端安全软件，以安静无弹窗与强大主动防御著称。',
     'Huorong Security is China\'s beloved lightweight endpoint security tool famous among PC gamers for zero bloat and crisp defense.',
     ('icon_word', 'huorong', '火绒安全')),
    ('custom_360security', '360 Security', '360安全', 'China', 'A', 'Security',
     '360 安全是中国用户体量最庞大的综合网络安全与数字安全巨头，拥有覆盖亿万 PC 用户的顶级商业曝光力。',
     '360 Security is China\'s largest consumer and enterprise digital security giant with massive mainstream PC reach.',
     ('icon_word', '360security', '360 Security')),
    ('custom_nordvpn', 'NordVPN', 'NordVPN', 'Lithuania', 'A', 'Security',
     'NordVPN 是全球知名度最高的网络安全与加密隧道服务品牌，常年重金赞助国际顶级主播、战队与电竞赛事。',
     'NordVPN is the world\'s most recognizable consumer VPN and online security brand, a staple sponsor across global esports.',
     ('icon_word', 'nordvpn', 'NordVPN')),
    ('custom_1password', '1Password', '1Password', 'Canada', 'B', 'Security',
     '1Password 是全球领先的密码与凭证安全管理平台，也是红牛 F1 车队等顶级体育 IP 的官方网络安全合作伙伴。',
     '1Password is a leading global password and enterprise access security platform, sponsoring premier international sports teams.',
     ('icon_word', '1password', '1Password')),
    ('custom_proton', 'Proton', 'Proton', 'Switzerland', 'B', 'Security',
     'Proton 是总部位于瑞士的端到端加密邮件、VPN 与隐私安全生态品牌，以极致隐私保护赢得全球科技受众信赖。',
     'Proton is Switzerland\'s privacy-first encrypted mail, VPN, and security ecosystem trusted by tech-savvy global audiences.',
     ('icon_word', 'proton', 'Proton')),

    # --- B. CS ARENA PLATFORMS (4) ---
    ('custom_faceit', 'FACEIT', 'FACEIT', 'United Kingdom', 'A', 'Media',
     'FACEIT 是全球最具影响力的 CS2 第三方竞技对战与 FPL 职业联赛平台，是职业选手日常训练与曝光的核心阵地。',
     'FACEIT is the world\'s premier competitive CS2 matchmaking and FPL platform, sitting at the heart of the pro ecosystem.',
     ('icon_word', 'faceit', 'FACEIT')),
    ('custom_pwa', 'Perfect World Arena', '完美平台', 'China', 'A', 'Media',
     '完美世界竞技平台（PWA）是 CS2 国服官方运营方打造的核心对战平台与 CNCS 职业联赛（PPL/CAC/上海 Major）主办生态。',
     'Perfect World Arena is the official Chinese CS2 competitive matchmaking platform powering Asia\'s largest esports ecosystem.',
     ('icon_word', 'pwa', '完美竞技平台')),
    ('custom_5eplay', '5EPlay', '5E对战平台', 'China', 'A', 'Media',
     '5E 对战平台（5EPlay）是亚洲历史最悠久、玩家基数最庞大的 CS 第三方对战平台与专业赛事媒体之一。',
     '5EPlay is one of Asia\'s largest and longest-running CS competitive matchmaking platforms and tournament organizers.',
     ('icon_word', '5eplay', '5EPlay')),
    ('custom_b5esports', 'B5 Esports', 'B5对战平台', 'China', 'B', 'Media',
     'B5 对战平台（B5 Esports）由明基电通生态打造，以严格反作弊环境与极限之地亚洲杯等经典赛事享誉亚洲 CS 圈。',
     'B5 Esports is a respected Asian CS competitive platform closely tied to eXTREMESLAND and grassroots LAN tournaments.',
     ('badge', (234, 88, 12, 255), 'B5', 'ESPORTS')),

    # --- C. REAL-LIFE CS2 SPONSORS & EXCHANGES (8) ---
    ('custom_qiddiya', 'Qiddiya', 'Qiddiya', 'Saudi Arabia', 'S', 'Culture',
     'Qiddiya（奇迪亚）是沙特斥巨资打造的全球电竞与文旅超级新城，也是电竞世界杯（EWC）及多支世界豪门的顶级金主。',
     'Qiddiya is Saudi Arabia\'s mega entertainment and esports capital, serving as an S-tier patron of global esports championships.',
     ('icon_word', 'qiddiya', 'Qiddiya')),
    ('custom_riyadhseason', 'Riyadh Season', 'Riyadh Season', 'Saudi Arabia', 'S', 'Culture',
     'Riyadh Season（利雅得季）是中东最具轰动效应的世界级体育与娱乐盛事品牌，以豪门级国际冠名赞助闻名全球。',
     'Riyadh Season is a blockbuster global sports and entertainment festival renowned for S-tier international sponsorships.',
     ('icon_word', 'riyadhseason', 'Riyadh Season')),
    ('custom_aramco', 'Saudi Aramco', 'Aramco', 'Saudi Arabia', 'S', 'Infrastructure',
     'Saudi Aramco（沙特阿美）是全球市值与盈利能力顶尖的能源与化工超级巨头，具备无可匹敌的 S 级商业实力。',
     'Saudi Aramco is one of the world\'s largest energy and industrial enterprises, offering elite S-tier global partnership prestige.',
     ('icon_word', 'aramco', 'aramco')),
    ('custom_okx', 'OKX', 'OKX', 'Seychelles', 'A', 'Finance',
     'OKX 是全球顶尖数字资产交易与 Web3 生态平台，长期担任曼城足球俱乐部与迈凯伦 F1 车队首席赞助商。',
     'OKX is a premier global crypto exchange and Web3 platform known for headline sponsorships with Manchester City and McLaren F1.',
     ('icon_word', 'okx', 'OKX')),
    ('custom_cryptocom', 'Crypto.com', 'Crypto.com', 'Singapore', 'A', 'Finance',
     'Crypto.com 是全球家喻户晓的加密金融平台，坐拥 F1、UFC 及洛杉矶湖人主场冠名等顶级国际体育赞助资产。',
     'Crypto.com is a globally recognized digital asset platform backing F1, UFC, and major international arena naming rights.',
     ('icon_word', 'cryptocom', 'Crypto.com')),
    ('custom_whitebit', 'WhiteBIT', 'WhiteBIT', 'Lithuania', 'B', 'Finance',
     'WhiteBIT 是欧洲最大的合规加密资产交易所之一，长期担任 NAVI 战队胸前赞助商及巴塞罗那足球俱乐部官方伙伴。',
     'WhiteBIT is one of Europe\'s largest crypto exchanges, famous in CS2 as a flagship partner of NAVI and FC Barcelona.',
     ('icon_word', 'whitebit', 'WhiteBIT')),
    ('custom_rollbit', 'Rollbit', 'Rollbit', 'Curacao', 'B', 'Betting',
     'Rollbit 是极具话题度的加密娱乐与体育竞猜平台，曾担任 FaZe Clan 胸前赞助与英超球队合作伙伴。',
     'Rollbit is a high-profile crypto gaming and wagering platform recognized across CS2 through major team jersey sponsorships.',
     ('icon_word', 'rollbit', 'Rollbit')),
    ('custom_kucoin', 'KuCoin', 'KuCoin', 'Seychelles', 'B', 'Finance',
     'KuCoin（库币）是全球主流数字资产交易平台，服务全球超 3,000 万用户，提供稳健的 B 级国际金融赞助。',
     'KuCoin is a major global cryptocurrency exchange serving tens of millions of users with dependable B-tier sponsorship backing.',
     ('icon_word', 'kucoin', 'KuCoin')),

    # --- D. FRONTIER AI (5) ---
    ('custom_perplexity', 'Perplexity', 'Perplexity', 'United States', 'B', 'Infrastructure',
     'Perplexity 是全球领军的实时 AI 回答引擎，以精准联网检索与极客口碑成为新一代科技赞助新贵。',
     'Perplexity is the leading real-time AI answer engine, bringing high-tech B-tier visibility among modern digital audiences.',
     ('lobe_pair', 'perplexity', 'perplexity_txt', 'Perplexity')),
    ('custom_cursor', 'Cursor', 'Cursor', 'United States', 'B', 'Infrastructure',
     'Cursor 是席卷全球开发者圈的现象级 AI 原生代码编辑器，拥有极高的年轻科技受众重合度。',
     'Cursor is the breakout AI-native code editor beloved by developers and tech-savvy esports fans worldwide.',
     ('lobe_pair', 'cursor', 'cursor_txt', 'Cursor')),
    ('custom_midjourney', 'Midjourney', 'Midjourney', 'United States', 'B', 'Infrastructure',
     'Midjourney 是全球最具审美标杆地位的 AI 图像生成实验室，完美契合电竞俱乐部视觉设计与周边创作需求。',
     'Midjourney is the benchmark generative AI art studio, an organic creative partner for esports branding and content teams.',
     ('lobe_pair', 'midjourney', 'midjourney_txt', 'Midjourney')),
    ('custom_elevenlabs', 'ElevenLabs', 'ElevenLabs', 'United States', 'B', 'Infrastructure',
     'ElevenLabs 是全球顶尖 AI 语音合成与多语种配音独角兽，助力电竞俱乐部打造全球化多语言赛事内容。',
     'ElevenLabs is the world leader in AI voice synthesis and dubbing, enabling multilingual esports storytelling.',
     ('lobe_pair', 'elevenlabs', 'elevenlabs_txt', 'ElevenLabs')),
    ('custom_suno', 'Suno', 'Suno', 'United States', 'C', 'Infrastructure',
     'Suno 是风靡全球的 AI 音乐创作平台，常用于电竞战队应援曲、集锦配乐与粉丝社区互动活动。',
     'Suno is a viral AI music creation platform great for esports team anthems, highlight soundtracks, and fan activations.',
     ('lobe_pair', 'suno', 'suno_txt', 'Suno')),

    # --- E. CRYPTO WALLETS & WEB3 PROTOCOLS (7) ---
    ('custom_tether', 'Tether', 'Tether', 'El Salvador', 'S', 'Finance',
     'Tether（USDT）是全球流通规模最大的稳定币发行巨头，拥有超千亿美元储备体量与欧洲顶级足球俱乐部股权投资。',
     'Tether (USDT) is the issuer of the world\'s largest stablecoin, commanding S-tier global financial scale and sports influence.',
     ('icon_word', 'tether', 'Tether')),
    ('custom_hyperliquid', 'Hyperliquid', 'Hyperliquid', 'Singapore', 'B', 'Finance',
     'Hyperliquid 是增长最迅猛的高性能链上永续合约交易所，在 Web3 交易者社区中拥有极高知名度与充裕资金。',
     'Hyperliquid is a breakout high-performance on-chain perpetuals exchange backed by massive trading volume and Web3 prestige.',
     ('icon_word', 'hyperliquid', 'Hyperliquid')),
    ('custom_polymarket', 'Polymarket', 'Polymarket', 'United States', 'B', 'Finance',
     'Polymarket 是全球最具影响力的链上预测市场平台，频繁覆盖重大体育赛事与全球热点事件，话题度极高。',
     'Polymarket is the world\'s premier prediction market platform with massive viral reach across live sports and global events.',
     ('icon_word', 'polymarket', 'Polymarket')),
    ('custom_phantom', 'Phantom', 'Phantom', 'United States', 'B', 'Finance',
     'Phantom 是 Solana 与多链生态最受欢迎的国民级加密钱包，坐拥超千万月活用户与炫酷年轻化视觉基因。',
     'Phantom is the flagship multichain crypto wallet with millions of active users and bold youth-oriented branding.',
     ('icon_word', 'phantom', 'Phantom')),
    ('custom_metamask', 'MetaMask', 'MetaMask', 'United States', 'B', 'Finance',
     'MetaMask（小狐狸钱包）是全球装机量最高的 Web3 自托管钱包，标志性狐狸图标在科技与电竞圈极具辨识度。',
     'MetaMask is the world\'s most widely used Web3 self-custody wallet, recognized globally by its iconic fox emblem.',
     ('icon_word', 'metamask', 'MetaMask')),
    ('custom_onekey', 'OneKey', 'OneKey', 'Hong Kong', 'C', 'Finance',
     'OneKey 是广受亚洲与国际极客青睐的开源加密硬件冷钱包品牌，设计与做工精致。',
     'OneKey is an acclaimed open-source hardware crypto wallet brand popular across Asian and international tech communities.',
     ('icon_word', 'onekey', 'OneKey')),
    ('custom_trezor', 'Trezor', 'Trezor', 'Czech Republic', 'C', 'Finance',
     'Trezor 是全球硬件加密钱包的开创者，源自捷克布拉格，在欧洲硬核科技群体中拥有极高公信力。',
     'Trezor is the Czech pioneer of hardware cryptocurrency wallets, respected across Europe for open-source security.',
     ('icon_word', 'trezor', 'Trezor')),

    # --- F. CS PRO PERIPHERALS & CONSUMER HARDWARE (8) ---
    ('custom_vaxee', 'VAXEE', 'VAXEE', 'Taiwan', 'B', 'Peripherals',
     'VAXEE 由前 ZOWIE 核心研发团队创立，以极致模具手感与零花哨的纯竞技理念深受全球 CS2 职业选手推崇。',
     'VAXEE was founded by veteran esports peripheral designers and is beloved by CS2 pros for pure tournament-grade mice and pads.',
     ('icon_word', 'vaxee', 'VAXEE')),
    ('custom_pulsar', 'Pulsar', 'Pulsar', 'South Korea', 'B', 'Peripherals',
     'Pulsar 是韩国高速崛起的超轻量化电竞外设领军品牌，与众多国际职业选手联名推出旗舰鼠标并赞助顶级战队。',
     'Pulsar is a leading South Korean ultralight esports peripheral brand partnering with pro rosters and star players worldwide.',
     ('icon_word', 'pulsar', 'Pulsar')),
    ('custom_lamzu', 'Lamzu', 'Lamzu', 'China', 'C', 'Peripherals',
     'Lamzu 是近年来席卷 CS2 赛场的高性价比超轻无线鼠标黑马品牌，职业选手使用率持续飙升。',
     'Lamzu is a surging ultralight wireless mouse brand rapidly gaining adoption among competitive CS2 players.',
     ('icon_word', 'lamzu', 'Lamzu')),
    ('custom_artisan', 'Artisan', 'Artisan', 'Japan', 'C', 'Peripherals',
     'Artisan（剑匠）是来自日本的手工级电竞鼠标垫天花板，疾风乙、零、雷电等型号几乎是 CS2 职业哥人手一张的标配。',
     'Artisan is Japan\'s gold-standard esports mousepad maker, an undisputed staple on pro CS2 desks worldwide.',
     ('icon_word', 'artisan', 'ARTISAN')),
    ('custom_wlmouse', 'WLMouse', 'WLMouse', 'China', 'C', 'Peripherals',
     'WLMouse（万灵竞记）以超轻镁合金镂空“魔兽”系列鼠标闻名全球 FPS 外设发烧友圈，视觉辨识度极强。',
     'WLMouse is famous among FPS enthusiasts for ultra-light magnesium exoskeleton gaming mice with unmistakable styling.',
     ('icon_word', 'wlmouse', 'WLMouse')),
    ('custom_xiaomi', 'Xiaomi', 'Xiaomi', 'China', 'S', 'Hardware',
     '小米（Xiaomi）是全球前列的消费电子、智能手机、电竞显示器与智能生态世界 500 强巨头，具备 S 级全球品牌号召力。',
     'Xiaomi is a Fortune Global 500 consumer electronics and smart-ecosystem powerhouse delivering S-tier global sponsorship scale.',
     ('icon_word', 'xiaomi', 'Xiaomi')),
    ('custom_huawei', 'Huawei', 'Huawei', 'China', 'S', 'Hardware',
     '华为（Huawei）是全球领先的 ICT 基础设施、高端智能终端与鸿蒙生态科技巨头，拥有顶级的 S 级研发与商业实力。',
     'Huawei is a global leader in ICT infrastructure and flagship consumer hardware with S-tier global corporate scale.',
     ('icon_word', 'huawei', 'HUAWEI')),
    ('custom_oneplus', 'OnePlus', 'OnePlus', 'China', 'A', 'Hardware',
     '一加（OnePlus）以高帧率性能手机与“不将就”极客基因著称，常年重金赞助海内外顶级电竞俱乐部与联赛。',
     'OnePlus is a performance-focused smartphone brand with a long history of sponsoring major international esports organizations.',
     ('icon_word', 'oneplus', 'OnePlus')),

    # --- G. ASIAN / GLOBAL PLATFORMS, PAYMENTS & FOOD/DRINK (14) ---
    ('custom_alipay', 'Alipay', 'Alipay', 'China', 'S', 'Finance',
     '支付宝（Alipay）是蚂蚁集团旗下的全球超级数字支付与生活服务平台，曾冠名欧洲杯等世界顶级大赛，妥妥的 S 级金主。',
     'Alipay is one of the world\'s largest digital payment super-apps and a global sponsor of premier international tournaments.',
     ('icon_word', 'alipay', 'Alipay')),
    ('custom_wechatpay', 'WeChat Pay', 'WeChat Pay', 'China', 'S', 'Finance',
     '微信支付（WeChat Pay）依托超十亿月活微信生态，覆盖全球数十个国家与地区的跨境消费，拥有顶格 S 级商业实力。',
     'WeChat Pay powers digital commerce for over a billion users across Asia and global travel hubs with S-tier scale.',
     ('icon_word', 'wechatpay', 'WeChat Pay')),
    ('custom_unionpay', 'UnionPay', 'UnionPay', 'China', 'S', 'Finance',
     '中国银联（UnionPay）是全球发卡量领先的国际银行卡组织，受理网络遍布 180+ 国家和地区，具备 S 级金融巨头底蕴。',
     'UnionPay is one of the world\'s largest global card payment networks accepted across 180+ countries and regions.',
     ('icon_word', 'unionpay', 'UnionPay')),
    ('custom_jd', 'JD.com', '京东', 'China', 'S', 'Logistics',
     '京东（JD.com）是中国自营电商与智慧物流世界 500 强巨头，旗下拥有 JDG 顶级电竞俱乐部并长期冠名国际赛事。',
     'JD.com is a Fortune Global 500 e-commerce and smart logistics titan deeply invested in top-tier global esports.',
     ('badge', (225, 37, 27, 255), 'JD', 'JD.COM')),
    ('custom_huya', 'Huya', '虎牙直播', 'China', 'A', 'Media',
     '虎牙直播（Huya）是中国领先的游戏与 CS2 赛事直播巨头，手握多项顶级国际大赛独播权与海量职业主播资源。',
     'Huya is China\'s premier game and CS2 tournament live-streaming platform with massive esports broadcast reach.',
     ('icon_word', 'huya', '虎牙直播')),
    ('custom_douyu', 'DouYu', '斗鱼直播', 'China', 'A', 'Media',
     '斗鱼直播（DouYu）是深耕硬核竞技与 FPS 直播生态的老牌弹幕视频平台，在亚洲 CS 观众群体中拥有极高热度。',
     'DouYu is a veteran Chinese esports live-streaming platform with a passionate FPS and CS tournament viewer base.',
     ('icon_word', 'douyu', '斗鱼直播')),
    ('custom_xiaohongshu', 'Xiaohongshu', '小红书', 'China', 'A', 'Media',
     '小红书（Xiaohongshu / RED）是亚洲最具影响力的生活方式与年轻群体社交内容社区，助力俱乐部破圈吸引海量新粉。',
     'Xiaohongshu is Asia\'s fastest-growing lifestyle and youth social platform, bringing huge crossover brand reach.',
     ('badge', (255, 36, 66, 255), '小红书', 'RED')),
    ('custom_telegram', 'Telegram', 'Telegram', 'UAE', 'A', 'Media',
     'Telegram 是全球月活近十亿的加密云端通讯与频道社区平台，也是东欧 CS 赛区与 Web3 社区最核心的资讯阵地。',
     'Telegram is a massive global messaging and community platform central to CIS CS2 fandom and Web3 ecosystems.',
     ('icon_word', 'telegram', 'Telegram')),
    ('custom_starbucks', 'Starbucks', 'Starbucks', 'United States', 'S', 'Consumables',
     '星巴克（Starbucks）是全球最大的连锁咖啡巨头，拥有遍布全世界的门店网络与世界顶级 S 级大众消费品牌力。',
     'Starbucks is the world\'s largest coffeehouse chain, delivering S-tier global lifestyle prestige and worldwide recognition.',
     ('icon_word', 'starbucks', 'Starbucks')),
    ('custom_luckin', 'Luckin Coffee', '瑞幸咖啡', 'China', 'A', 'Consumables',
     '瑞幸咖啡（Luckin Coffee）以超两万家门店与高频爆款联名营销闻名，极具年轻职场与大学生电竞受众号召力。',
     'Luckin Coffee is Asia\'s runaway coffee chain giant famous for viral youth collaborations and massive daily reach.',
     ('icon_word', 'luckin', 'luckin coffee')),
    ('custom_mixue', 'Mixue', '蜜雪冰城', 'China', 'A', 'Consumables',
     '蜜雪冰城（Mixue）是全球门店数突破四万家的现象级茶饮连锁巨头，“雪王” IP 国民度拉满，赞助趣味性十足。',
     'Mixue is the world\'s largest bubble tea and ice cream chain by store count, bringing iconic viral youth appeal.',
     ('badge', (230, 0, 18, 255), '蜜雪冰城', 'MIXUE')),
    ('custom_dominos', "Domino's", "Domino's", 'United States', 'A', 'Consumables',
     '达美乐比萨（Domino\'s）是全球披萨外送龙头，看比赛点披萨与电竞观赛文化天然契合，常年活跃于游戏联名营销。',
     'Domino\'s is the global pizza delivery leader, a natural match for esports watch parties and late-night bootcamp fuel.',
     ('icon_word', 'dominos', "Domino's")),
    ('custom_pizzahut', 'Pizza Hut', 'Pizza Hut', 'United States', 'A', 'Consumables',
     '必胜客（Pizza Hut）是享誉全球的休闲餐饮连锁巨头，多次联动顶级游戏 IP 与电竞线下观赛活动。',
     'Pizza Hut is an iconic global restaurant chain with extensive gaming crossovers and esports event activations.',
     ('icon_word', 'pizzahut', 'Pizza Hut')),
    ('custom_subway', 'Subway', 'Subway', 'United States', 'A', 'Consumables',
     '赛百味（Subway）是全球门店分布最广的健康轻食三明治连锁品牌，为注重选手饮食管理的职业俱乐部提供 A 级支持。',
     'Subway is one of the world\'s most ubiquitous quick-service restaurant brands, aligning well with pro player nutrition.',
     ('icon_word', 'subway', 'SUBWAY')),

    # --- H. eSIM & GLOBAL NATIONAL POSTS (6) ---
    ('custom_airalo', 'Airalo', 'Airalo', 'Singapore', 'B', 'Travel',
     'Airalo 是全球首个且规模最大的消费级旅行 eSIM 独角兽商店，覆盖 200+ 国家和地区，是跨国参赛战队的理想出行赞助商。',
     'Airalo is the world\'s largest travel eSIM marketplace covering 200+ countries, tailor-made for globally touring CS2 teams.',
     ('icon_word', 'airalo', 'Airalo')),
    ('custom_holafly', 'Holafly', 'Holafly', 'Spain', 'C', 'Travel',
     'Holafly 是欧洲知名的不限量国际旅行 eSIM 品牌，凭借高人气社媒投放深受全球年轻旅行者与电竞从业者欢迎。',
     'Holafly is a fast-growing European unlimited travel eSIM provider popular with international travelers and esports crews.',
     ('icon_word', 'holafly', 'Holafly')),
    ('custom_chinapost', '中国邮政', '中国邮政', 'China', 'S', 'Logistics',
     '中国邮政（China Post）是全球营收规模稳居世界前列的国有邮政与金融物流超级巨头，具备顶格 S 级国家队实力。',
     'China Post is one of the highest-revenue postal and logistics giants on Earth, commanding S-tier institutional scale.',
     ('badge', (0, 127, 62, 255), '中国邮政', 'CHINA POST', (255, 220, 40, 255))),
    ('custom_japanpost', '日本郵便', '日本郵便', 'Japan', 'A', 'Logistics',
     '日本郵便（Japan Post）是日本极具信赖度的国家级邮政与综合寄递集团，拥有深厚的国民级品牌声誉。',
     'Japan Post is Japan\'s trusted national postal and parcel carrier, offering prestigious A-tier Asian sponsorship.',
     ('icon_word', 'japanpost', '日本郵便')),
    ('custom_laposte', 'La Poste', 'La Poste', 'France', 'A', 'Logistics',
     'La Poste（法国邮政）是法国标志性国家邮政与欧洲物流巨头，在法国及西欧 CS 赛区拥有极高国民认知度。',
     'La Poste is France\'s iconic national postal and European logistics group with premier Western European brand recognition.',
     ('icon_word', 'laposte', 'La Poste')),
    ('custom_deutschepost', 'Deutsche Post', 'Deutsche Post', 'Germany', 'A', 'Logistics',
     'Deutsche Post（德国邮政）是欧洲规模最大的邮政服务集团（DHL 集团本土旗舰），与德国 CS 电竞圣地科隆深度契合。',
     'Deutsche Post is Europe\'s largest postal service leader and flagship German carrier, deeply rooted in Europe\'s CS heartland.',
     ('icon_word', 'deutschepost', 'Deutsche Post')),
]

# 1. Merge into custom_sponsors.json idempotently
existing = json.load(open(CFG_PATH, encoding='utf-8'))
by_id = {x['Id']: x for x in existing}
added = 0
for row in BATCH3:
    sid, name, nick, country, tier, stype, zh, en, _ = row
    entry = {
        'Id': sid, 'Name': name, 'Nick': nick, 'Country': country,
        'Tier': tier, 'Type': stype, 'DescriptionZh': zh, 'DescriptionEn': en
    }
    if sid not in by_id:
        existing.append(entry)
        by_id[sid] = entry
        added += 1
    else:
        by_id[sid].update(entry)

with open(CFG_PATH, 'w', encoding='utf-8') as f:
    json.dump(existing, f, ensure_ascii=False, indent=2)
print(f'custom_sponsors.json updated: added={added}, total={len(existing)}')

# 2. Image helpers
def load_font(size, bold=True, cjk=False):
    cands = (
        [r'C:\Windows\Fonts\msyhbd.ttc', r'C:\Windows\Fonts\simhei.ttf', r'C:\Windows\Fonts\segoeuib.ttf']
        if cjk else
        [r'C:\Windows\Fonts\segoeuib.ttf', r'C:\Windows\Fonts\arialbd.ttf', r'C:\Windows\Fonts\msyhbd.ttc']
    )
    for p in cands:
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def has_cjk(s):
    return any('\u4e00' <= ch <= '\u9fff' for ch in s)

def trim_alpha(img, pad=2):
    img = img.convert('RGBA')
    bbox = img.getbbox()
    if not bbox: return img
    x0, y0, x1, y1 = bbox
    return img.crop((max(0, x0-pad), max(0, y0-pad), min(img.width, x1+pad), min(img.height, y1+pad)))

def gentle_fit(img, size=512, margin=42):
    img = trim_alpha(img)
    hi = size * 2
    m = margin * 2
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))
    scale = min((hi - m*2)/max(1, img.width), (hi - m*2)/max(1, img.height))
    nw, nh = max(1, int(round(img.width * scale))), max(1, int(round(img.height * scale)))
    canvas.alpha_composite(img.resize((nw, nh), Image.Resampling.LANCZOS), ((hi-nw)//2, (hi-nh)//2))
    canvas = canvas.filter(ImageFilter.GaussianBlur(radius=0.5))
    return canvas.resize((size, size), Image.Resampling.LANCZOS)

def render_word(word, color=(248, 250, 252, 255), size=160):
    fnt = load_font(size, bold=True, cjk=has_cjk(word))
    dummy = Image.new('RGBA', (2400, 420), (0, 0, 0, 0))
    ImageDraw.Draw(dummy).text((24, 56), word, font=fnt, fill=color)
    return trim_alpha(dummy)

def round_icon(im):
    im = im.convert('RGBA')
    # If mostly opaque square, round its corners cleanly
    s = min(im.width, im.height)
    im = ImageOps.fit(im, (s, s), Image.Resampling.LANCZOS)
    corners_opaque = sum(1 for pt in [(0,0),(s-1,0),(0,s-1),(s-1,s-1)] if im.getpixel(pt)[3] > 200)
    if corners_opaque >= 3:
        mask = Image.new('L', (s, s), 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, s-1, s-1], radius=int(s*0.24), fill=255)
        tmp = Image.new('RGBA', (s, s), (0, 0, 0, 0))
        tmp.paste(im, (0, 0), mask)
        return tmp
    return trim_alpha(im)

def build_badge(bg_rgba, main_txt, sub_txt='', accent_rgba=(255, 255, 255, 230)):
    hi = 1024
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))
    mask = Image.new('L', (hi, hi), 0)
    pad = 72
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, hi-pad, hi-pad], radius=180, fill=255)
    canvas.paste(Image.new('RGBA', (hi, hi), bg_rgba), (0, 0), mask)

    w1 = render_word(main_txt, color=(255, 255, 255, 255), size=210 if len(main_txt) <= 4 else 160)
    max_w = hi - 220
    if w1.width > max_w:
        sc = max_w / w1.width
        w1 = w1.resize((max_w, max(1, int(w1.height * sc))), Image.Resampling.LANCZOS)

    if sub_txt:
        w2 = render_word(sub_txt, color=accent_rgba, size=86)
        if w2.width > max_w:
            sc = max_w / w2.width
            w2 = w2.resize((max_w, max(1, int(w2.height * sc))), Image.Resampling.LANCZOS)
        tot_h = w1.height + 36 + w2.height
        y0 = (hi - tot_h) // 2
        canvas.alpha_composite(w1, ((hi - w1.width)//2, y0))
        canvas.alpha_composite(w2, ((hi - w2.width)//2, y0 + w1.height + 36))
    else:
        canvas.alpha_composite(w1, ((hi - w1.width)//2, (hi - w1.height)//2))

    canvas = canvas.filter(ImageFilter.GaussianBlur(radius=0.5))
    return canvas.resize((512, 512), Image.Resampling.LANCZOS)

def build_lockup(icon_path, txt_path=None, word=''):
    icon = round_icon(Image.open(icon_path))
    target_h = 220
    iw = max(1, int(round(icon.width * (target_h / max(1, icon.height)))))
    icon_r = icon.resize((iw, target_h), Image.Resampling.LANCZOS)

    if txt_path and os.path.exists(txt_path):
        txt_r = trim_alpha(Image.open(txt_path).convert('RGBA'))
        th = int(target_h * 0.68)
        tw = max(1, int(round(txt_r.width * (th / max(1, txt_r.height)))))
        txt_r = txt_r.resize((tw, th), Image.Resampling.LANCZOS)
    else:
        txt_r = render_word(word)
        th = int(target_h * 0.66)
        tw = max(1, int(round(txt_r.width * (th / max(1, txt_r.height)))))
        txt_r = txt_r.resize((tw, th), Image.Resampling.LANCZOS)

    gap = 26
    total_w = iw + gap + txt_r.width
    total_h = max(target_h, txt_r.height)
    if total_w > total_h * 3.6:
        sw = max(iw, txt_r.width)
        sh = target_h + 36 + txt_r.height
        comp = Image.new('RGBA', (sw + 20, sh + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, ((sw - iw)//2 + 10, 10))
        comp.alpha_composite(txt_r, ((sw - txt_r.width)//2 + 10, target_h + 46))
    else:
        comp = Image.new('RGBA', (total_w + 20, total_h + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, (10, (total_h - target_h)//2 + 10))
        comp.alpha_composite(txt_r, (10 + iw + gap, (total_h - txt_r.height)//2 + 10))
    return gentle_fit(comp, margin=40)

built = []
for row in BATCH3:
    sid, name = row[0], row[1]
    spec = row[8]
    kind = spec[0]
    if kind == 'badge':
        bg = spec[1]; mtxt = spec[2]; stxt = spec[3]
        acc = spec[4] if len(spec) > 4 else (255, 255, 255, 230)
        im = build_badge(bg, mtxt, stxt, acc)
    elif kind == 'lobe_pair':
        ip = os.path.join(RAW3, spec[1] + '.png')
        tp = os.path.join(RAW3, spec[2] + '.png')
        im = build_lockup(ip, tp if os.path.exists(tp) else None, spec[3])
    else:
        ip = os.path.join(RAW3, spec[1] + '.png')
        if os.path.exists(ip):
            im = build_lockup(ip, None, spec[2])
        else:
            im = build_badge((37, 99, 235, 255), spec[2], '')
    im.save(os.path.join(OUT_DIR, f'{sid}.png'), 'PNG', optimize=True)
    built.append((sid.replace('custom_', ''), im))

print(f'Generated {len(built)} batch-3 sponsor logos -> {OUT_DIR}')

# Build 7x10 compact visual contact sheet for QA
cols = 7
rows = (len(built) + cols - 1) // cols
cell, pad = 160, 12
sheet = Image.new('RGBA', (cols*(cell+pad)+pad, rows*(cell+pad+22)+pad), (14, 21, 37, 255))
dr = ImageDraw.Draw(sheet)
lf = load_font(13, bold=True)
for idx, (slug, im) in enumerate(built):
    r, c = divmod(idx, cols)
    x = pad + c*(cell+pad)
    y = pad + r*(cell+pad+22)
    dr.rounded_rectangle([x, y, x+cell, y+cell], radius=12, fill=(24, 34, 54, 255), outline=(48, 66, 98, 255), width=2)
    sheet.alpha_composite(im.resize((cell-16, cell-16), Image.Resampling.LANCZOS), (x+8, y+8))
    dr.text((x+6, y+cell+3), slug, font=lf, fill=(210, 224, 245, 255))
sheet.save(CONTACT3, 'PNG')
print('Contact sheet saved ->', CONTACT3)
