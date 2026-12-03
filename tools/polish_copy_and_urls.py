import json
import re
from pathlib import Path

ROOT = Path(r".")
CS_PATH = ROOT / "config" / "custom_sponsors.json"

# Hand-crafted natural, witty, zero-AI-cliché descriptions for the sketchy / niche virtual card & standout brands
CUSTOM_DESC_OVERRIDES = {
    "custom_sponsor_supay": "主打“免 KYC 极速开卡”的超小众跨境虚拟卡平台，公开资料寥寥无几，合规背景基本全靠猜。友情提醒：钱包里的钱又不是大风刮来的，在游戏里签它领点虚拟奖金图一乐就行，现实里千万别手痒真去开卡充钱。",
    "custom_sponsor_huitongcard": "经常在 YouTube 等海外信息流广告里刷脸的免 KYC 虚拟卡服务商，体量很小、监管透明度堪忧。友情提醒：广告刷到划走就行，真往里充钱万一哪天打不开网页可没地儿讲理，游戏里看看乐子得了。",
    "custom_sponsor_wovia": "一家标榜“零门槛、免 KYC”的小众跨境虚拟卡与链上充值平台，牌照与合规资质相当模糊。友情提醒：免 KYC 听着省事，可真金白银充进去安全全凭缘分——游戏里签个赞助赚点零花钱没毛病，现实里捂紧钱包别轻易开卡。",
    "custom_sponsor_tevau": "小众链上虚拟卡与数字支付服务商，主打加密资产直充消费。友情提醒：这类新兴小众卡平台规则说变就变，图鉴里认识一下就行，现实里别轻易大额充值开卡。",
    "custom_sponsor_biyapay": "主打多币种跨境汇款与数字资产出入金的小众金融工具。友情提醒：涉及跨境资金和虚拟卡业务风控门槛高，真要用前务必核实合规资质，别图省事盲目开卡。",
    "custom_sponsor_dpt": "专注跨境数字支付与加密结算的小众金融科技服务商。友情提醒：体量较小且业务偏灰区边缘，现实里遇到同类小众支付工具记得多留个心眼，别轻易往里打大钱。",
    "custom_sponsor_ypt": "面向小众数字消费与跨境结算场景的新兴支付平台，公开合规披露有限。友情提醒：在游戏里拿它凑个前期赞助挺香，现实里开卡充钱还是优先选正经持牌大机构。",
    "custom_sponsor_infini": "主打稳定币生息与链上消费卡的新兴 Web3 支付应用。友情提醒：链上虚拟卡赛道迭代极快，现实里体验前先掂量好风险，别把身家全塞进一张小众卡里。",
    "custom_sponsor_plasma": "围绕稳定币零手续费转账与链上支付打造的 Web3 结算网络。友情提醒：Web3 支付项目波动和政策风险都不小，现实里尝鲜可以，重仓开卡需谨慎。",
    "custom_sponsor_bitmart": "曾活跃于全球市场的加密货币交易平台，经历过安全风波与剧烈收缩，如今主要作为币圈老牌名字被玩家记住。",
    "custom_sponsor_gemmy": "面向普通用户和开发者的第三方 AI 对话聚合平台（原名 Gemmy AI，现已正式更名为 Jimmy AI），把多家主流模型打包进一个界面。",
    "custom_sponsor_nova": "小众第三方 AI 对话与效率工具，主打轻量化多模型接入体验。",
    "custom_sponsor_merlin_ai": "装在浏览器侧边栏里的第三方 AI 聚合插件，看网页、写邮件、总结长文时随时呼出调用各家大模型。",
    "custom_sponsor_mpchat": "主打轻量与隐私通信的小众即时通讯软件，用户圈层相对垂直。",
    "custom_sponsor_estkme": "面向折腾党的硬件级可写 eSIM 实体卡（eUICC）品牌，能让原本不支持 eSIM 的手机通过实体卡槽写入并切换多张境外 eSIM。",
    "custom_sponsor_chatgpt": "OpenAI 推出的现象级生成式 AI 对话平台，几乎重新定义了大众对人工智能的认知，覆盖问答、编程、写作与多模态交互。",
    "custom_sponsor_claude": "Anthropic 研发的前沿大语言模型助手，以细腻的文字表达、强悍的代码能力与超长上下文理解在开发者圈口碑极佳。",
    "custom_sponsor_deepseek": "深度求索（DeepSeek）推出的高性价比开源推理大模型，以极低训练成本和强悍逻辑推理能力震动全球 AI 圈。",
    "custom_sponsor_grok": "xAI 打造的实时对话大模型，深度接入 X（原 Twitter）实时信息流，风格直率且背靠庞大的算力集群。",
    "custom_sponsor_qwen": "通义千问（Qwen）是阿里云推出的开源与云端大模型家族，在开源社区装机量名列前茅，背靠阿里巴巴庞大的技术生态。",
    "custom_sponsor_yuanbao": "腾讯元宝是腾讯推出的消费级 AI 助手，整合混元大模型与微信/公众号生态检索能力。",
    "custom_sponsor_ernie": "文心一言（ERNIE）是百度旗下的核心大语言模型产品，依托百度多年中文搜索与知识图谱积累打造。",
    "custom_sponsor_mistral": "法国明星 AI 实验室 Mistral AI，以高效轻量的开源权重模型成为欧洲人工智能领域的旗帜。",
    "custom_sponsor_zhipu": "智谱 AI（Z.ai）源自清华技术成果转化，是国内最早布局 GLM 基座大模型与智能体生态的头部厂商之一。",
    "custom_sponsor_kimi": "月之暗面（Moonshot AI）推出的智能助手，凭借国内率先落地的超长无损上下文窗口迅速出圈。",
    "custom_sponsor_inflection": "美国 AI 初创公司 Inflection AI，以主打温和陪伴感与情绪价值的个人对话助手 Pi 闻名。",
    "custom_sponsor_usdc": "由美国合规机构 Circle 发行的主流美元稳定币，1:1 锚定美元储备，曾登上英超切尔西球衣胸前广告。",
    "custom_sponsor_gateio": "创立于 2013 年的老牌加密货币交易所，以币种丰富著称，曾重金赞助红牛 F1 车队。",
    "custom_sponsor_bitget": "全球头部加密货币与跟单交易平台，近年来在梅西及欧洲顶级足球联赛赞助上出手阔绰。",
    "custom_sponsor_htx": "原名火币（Huobi）的老牌数字资产交易平台，拥有十余年币圈运营历史。",
    "custom_sponsor_dtcpay": "总部位于新加坡的持牌数字支付与跨境结算机构，打通法币与合规稳定币的商业收单场景。",
    "custom_sponsor_saily": "由知名安全厂商 Nord Security 推出的全球旅行 eSIM 应用，落地即连当地网络，省去频繁换实体卡的麻烦。",
    "custom_sponsor_drimsim": "主打全球按量计费（用多少扣多少）的国际漫游实体 SIM 与 eSIM 服务商，覆盖近 200 个国家，适合不定期出国的用户。",
    "custom_sponsor_huanyin": "深圳市幻隐科技（HUADISK）旗下国产存储硬件品牌，靠高性价比 SSD 固态硬盘和内存条在装机玩家圈攒下不少人气。",
    "custom_sponsor_hostnownow": "尼日利亚本土的域名注册与虚拟主机服务商，主要服务西非地区的中小企业建站与开发者托管需求。",
    "custom_sponsor_tfhost": "扎根尼日利亚的本土网站托管与域名注册商，以亲民的本地化主机套餐在当地站长圈小有名气。",
    "custom_sponsor_spaceship": "Namecheap 推出的新一代域名注册与数字资产平台，界面极简现代、域名续费和首年价格卷得很凶。",
    "custom_sponsor_hostinger": "起源于立陶宛的全球头部网站托管与 VPS 服务商，以低价高配虚拟主机和一站式建站工具横扫全球 150 多个国家。",
}

# Automated de-AI-ification cleanup for remaining custom descriptions (removes robotic "esports sponsorship filler" clauses)
FILLER_PATTERNS = [
    r"[，,]\s*(?:深受顶级电竞俱乐部青睐|深受.*?青睐|是注重.*?的理想合作伙伴|适合活跃在国际赛场的电竞战队|适合正在稳步成长.*?的职业战队|适合新晋或次级职业战队.*?|为成长型电竞俱乐部提供.*?|为次级与新组建的电竞战队提供.*?|为俱乐部提供极具吸引力的商业合作方案|为战队提供稳健的\s*[SABCD]\s*级商业赞助|具备\s*[SABCD]\s*级豪门赞助实力|拥有极高的国际金融公信力与\s*[SABCD]\s*级预算|拥有顶级的品牌预算与赛事联动资源|赞助合作稳健可靠|与电竞观众群体有着极高的品牌契合度|完美契合常年飞往世界各地参加线下\s*LAN\s*赛事的电竞战队|适合国际化运营的电竞俱乐部)[。.]?",
    r"（dpt\.xyz）",
]


def clean_ai_tone(text: str) -> str:
    s = text.strip()
    for pat in FILLER_PATTERNS:
        s = re.sub(pat, "", s)
    s = s.rstrip("，,；; ")
    if s and s[-1] not in "。！？!?.":
        s += "。"
    return s


# Match by normalized Name (case-insensitive) so every single brand gets hit regardless of Id prefix!
NAME_DESC_OVERRIDES = {
    "supay": CUSTOM_DESC_OVERRIDES["custom_sponsor_supay"],
    "huitongcard": CUSTOM_DESC_OVERRIDES["custom_sponsor_huitongcard"],
    "wovia": CUSTOM_DESC_OVERRIDES["custom_sponsor_wovia"],
    "tevau": CUSTOM_DESC_OVERRIDES["custom_sponsor_tevau"],
    "biyapay": CUSTOM_DESC_OVERRIDES["custom_sponsor_biyapay"],
    "dpt": CUSTOM_DESC_OVERRIDES["custom_sponsor_dpt"],
    "ypt": CUSTOM_DESC_OVERRIDES["custom_sponsor_ypt"],
    "infini": CUSTOM_DESC_OVERRIDES["custom_sponsor_infini"],
    "plasma": CUSTOM_DESC_OVERRIDES["custom_sponsor_plasma"],
    "bitmart": CUSTOM_DESC_OVERRIDES["custom_sponsor_bitmart"],
    "jimmy ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_gemmy"],
    "nova ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_nova"],
    "merlin ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_merlin_ai"],
    "mpchat": CUSTOM_DESC_OVERRIDES["custom_sponsor_mpchat"],
    "estk.me": CUSTOM_DESC_OVERRIDES["custom_sponsor_estkme"],
    "chatgpt": CUSTOM_DESC_OVERRIDES["custom_sponsor_chatgpt"],
    "claude": CUSTOM_DESC_OVERRIDES["custom_sponsor_claude"],
    "deepseek": CUSTOM_DESC_OVERRIDES["custom_sponsor_deepseek"],
    "grok": CUSTOM_DESC_OVERRIDES["custom_sponsor_grok"],
    "qwen": CUSTOM_DESC_OVERRIDES["custom_sponsor_qwen"],
    "tencent yuanbao": CUSTOM_DESC_OVERRIDES["custom_sponsor_yuanbao"],
    "ernie": CUSTOM_DESC_OVERRIDES["custom_sponsor_ernie"],
    "mistral ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_mistral"],
    "zhipu ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_zhipu"],
    "kimi": CUSTOM_DESC_OVERRIDES["custom_sponsor_kimi"],
    "inflection ai": CUSTOM_DESC_OVERRIDES["custom_sponsor_inflection"],
    "usdc": CUSTOM_DESC_OVERRIDES["custom_sponsor_usdc"],
    "gate.io": CUSTOM_DESC_OVERRIDES["custom_sponsor_gateio"],
    "bitget": CUSTOM_DESC_OVERRIDES["custom_sponsor_bitget"],
    "htx": CUSTOM_DESC_OVERRIDES["custom_sponsor_htx"],
    "dtcpay": CUSTOM_DESC_OVERRIDES["custom_sponsor_dtcpay"],
    "saily": CUSTOM_DESC_OVERRIDES["custom_sponsor_saily"],
    "drimsim": CUSTOM_DESC_OVERRIDES["custom_sponsor_drimsim"],
    "幻隐": CUSTOM_DESC_OVERRIDES["custom_sponsor_huanyin"],
    "hostnownow": CUSTOM_DESC_OVERRIDES["custom_sponsor_hostnownow"],
    "tfhost": CUSTOM_DESC_OVERRIDES["custom_sponsor_tfhost"],
    "spaceship": CUSTOM_DESC_OVERRIDES["custom_sponsor_spaceship"],
    "hostinger": CUSTOM_DESC_OVERRIDES["custom_sponsor_hostinger"],
}


def main():
    cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
    overridden = 0
    cleaned = 0
    for sp in cs:
        key = sp.get("Name", "").strip().lower()
        if key in NAME_DESC_OVERRIDES:
            sp["DescriptionZh"] = NAME_DESC_OVERRIDES[key]
            overridden += 1
        else:
            old = sp.get("DescriptionZh", "")
            new = clean_ai_tone(old)
            if new != old:
                sp["DescriptionZh"] = new
                cleaned += 1

    CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Polished custom_sponsors.json: hand-rewritten={overridden}, de-AI-cleaned={cleaned}, total={len(cs)}")


if __name__ == "__main__":
    main()
