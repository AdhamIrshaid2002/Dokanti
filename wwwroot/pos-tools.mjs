// Product pictograms are inferred from names; no external image service or data migration.
export function normalizeName(value){return String(value??'').normalize('NFKC').toLowerCase().replace(/[\u064b-\u065f\u0670\u0640]/g,'').replace(/[أإآٱ]/g,'ا').replace(/ى/g,'ي').replace(/ة/g,'ه');}
const rules=[
 ['🥚',/بيض|egg/],['🍞',/خبز|توست|كعك|صمون|رغيف|ارغفه|معجنات|مخبوز|bread|toast|bun/],
 ['🥐',/كرواسون|croissant/],['🥛',/حليب|لبن|زبادي|شنينه|milk|yogurt/],['🧀',/جبن|لبنه|cheese/],
 ['🍅',/بندور|طماطم|tomato/],['🥔',/بطاط|potato/],['🧅',/بصل|onion/],['🥒',/خيار|cucumber/],['🥕',/جزر|carrot/],['🧄',/ثوم|garlic/],['🥬',/خس|ملفوف|خضار|سبانخ|جرجير|lettuce|vegetable/],
 ['🍌',/موز|banana/],['🍎',/تفاح|apple/],['🍊',/برتقال|مندلينا|orange/],['🍋',/ليمون|lemon/],['🍇',/عنب|grape/],['🍉',/بطيخ|watermelon/],['🍓',/فراول|strawberry/],['🍑',/خوخ|دراق|peach/],['🍐',/اجاص|كمثري|pear/],['🌴',/تمر|بلح|dates/],
 ['🥤',/عصير|مشروب|كولا|بيبسي|juice|soda/],['💧',/مياه|ميه|ماء|water/],['☕',/قهوه|نسكافيه|coffee/],['🍵',/شاي|tea/],['🍚',/ارز|رز|rice/],['🍝',/معكرون|مكرون|شعيريه|pasta/],['🌾',/طحين|دقيق|قمح|flour/],['🧂',/ملح|بهار|سكر|salt|sugar|spice/],['🫒',/زيت|زيتون|olive/],['🍫',/شوكولات|chocolate/],['🍪',/بسكوت|بسكويت|cookie|biscuit/],['🍬',/حلو|سكاكر|candy/],['🍗',/دجاج|chicken/],['🥩',/لحم|meat/],['🐟',/سمك|تونه|fish|tuna/],['🧼',/صابون|شامبو|منظف|soap|shampoo/],['🧻',/محارم|مناديل|ورق تواليت|tissue/],['🥫',/معلب|فول|حمص|عدس|canned/]
];
// Drinks take precedence over a fruit in their flavour (e.g. عصير برتقال).
export function productIcon(name){const n=normalizeName(name);if(/عصير|مشروب|كولا|بيبسي|juice|soda/.test(n))return '🥤';return rules.find(([,pattern])=>pattern.test(n))?.[0]??'📦';}
export const quickProducts=(products,query='')=>products.filter(p=>!String(p.barcode??'').trim()&&normalizeName(p.name).includes(normalizeName(query).trim()));
export const barcodeMatch=(products,code)=>{const key=String(code??'').trim();return key?products.find(p=>String(p.barcode??'').trim()===key):undefined;};
