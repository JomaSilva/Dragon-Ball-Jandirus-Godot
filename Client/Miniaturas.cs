using Godot;
using Jandirus.Core.Items;

namespace Jandirus.Client;

/// <summary>
/// O PRIMEIRO QUADRO DE UM SPRITE, VIRADO TEXTURA -- o icone de um item, de uma construcao, de uma
/// tecnica. UM carregador, pra mochila, pra aba Equip, pra aba Tech, pro fantasma de assentar e pro
/// card de skill.
///
/// ============================ ERAM QUATRO COPIAS, E TRES ESTAVAM ERRADAS ============================
/// `TelaDeInventario`, `MenuJogo.Equip`, `MenuJogo.Tech` e `TelaDeConstrucao` tinham cada uma a sua
/// copia. So a da bancada de pesquisa SANEAVA o nome do estado do jeito que o conversor de `.dmi`
/// saneia (minusculas, tudo que nao e letra ou digito vira `_`): as outras tres procuravam
/// `HasAnimation("Radar")` numa folha cuja animacao se chama `radar`, nao achavam, e caiam no
/// PRIMEIRO estado da folha -- o Nav System saia com o icone de outra coisa na aba Equip, e o
/// catalogo da aba Tech mostrava uma bala no lugar do Dragon Radar (o dono viu os dois). A bancada de
/// pesquisa, com a copia certa, desenhava tudo certo -- e foi ela que o dono mostrou como referencia.
///
/// Uma copia so tem um jeito de errar, e quando erra, erra em todo lugar de uma vez -- que e como se
/// descobre.
/// ==================================================================================================
/// </summary>
public static class Miniaturas
{
	private static readonly Dictionary<string, Texture2D?> _cache = new(StringComparer.Ordinal);

	/// <summary>A textura do primeiro quadro de `estado` em `arte`, ou nula sem folha nem estado com quadro.</summary>
	public static Texture2D? De(string arte, string estado)
	{
		string chave = arte + "|" + estado;
		if (_cache.TryGetValue(chave, out Texture2D? pronta)) return pronta;
		Texture2D? tex = Carregar(arte, estado);
		_cache[chave] = tex;
		return tex;
	}

	/// <summary>O icone de um item do catalogo -- a arte e o estado que o `ItemDef` declara.</summary>
	public static Texture2D? DoItem(ItemDef def) => De(def.Arte, def.Estado);

	/// <summary>
	/// (2026-10-19) SO O DESENHO do primeiro quadro de `estado` em `arte`: o recorte pelos pixels visiveis (alfa acima de zero), sem o
	/// vazio em volta. E o que deixa AMPLIAR um sprite pequeno num quadro grande -- a Esfera do Dragao e uma bola de 9x9 (a da Terra) ou
	/// 16x16 (a de Namek) no meio de um quadro de 32x32, e ampliar o quadro inteiro amplia o vazio junto. Os pixels sao os MESMOS do
	/// quadro (o recorte aponta pra mesma folha). Nulo sem quadro; o quadro inteiro se a imagem nao vier (headless) ou nao tiver vazio.
	/// </summary>
	public static Texture2D? Recortada(string arte, string estado)
	{
		string chave = "recorte|" + arte + "|" + estado;
		if (_cache.TryGetValue(chave, out Texture2D? pronta)) return pronta;
		Texture2D? quadro = De(arte, estado), tex = quadro;
		if (quadro?.GetImage() is { } img && !img.IsEmpty() && img.GetUsedRect() is { Size: { X: > 0, Y: > 0 } } visivel && visivel.Size != img.GetSize())
		{
			// O QUADRO JA E UM PEDACO DA FOLHA (`AtlasTexture`): o recorte e a regiao dele, deslocada ate a parte visivel.
			(Texture2D folha, Vector2 origem) = quadro is AtlasTexture { Atlas: { } a } at ? (a, at.Region.Position) : (quadro, Vector2.Zero);
			tex = new AtlasTexture { Atlas = folha, Region = new Rect2(origem + visivel.Position, visivel.Size), FilterClip = true };
		}
		_cache[chave] = tex;
		return tex;
	}

	/// <summary>
	/// (2026-10-15) O ICONE DE UM ITEM COMO O DONO DA MOCHILA O VE: os PESOS de treino com a arte que escolheram pra eles
	/// (dono: *"o icone do peso no inventario e o q vc dropa n muda quando vc muda a aparencia do peso, so muda quando vc
	/// veste"*); todo o resto, o <see cref="DoItem"/>. (2026-10-18) A arte e a do PROPRIO peso, que vai no id dele -- dois pesos, dois icones.
	/// </summary>
	public static Texture2D? DoItemNaMochila(ItemDef def) =>
		PesoDeTreino.EhPeso(def.Id) && DosPesos(PesoDeTreino.ArteDe(def.Id)) is { } tex ? tex : DoItem(def);

	/// <summary>O retrato dos pesos numa arte escolhida, na pose do icone de fabrica. Nulo sem escolha (ou com o defeito ligado).</summary>
	public static Texture2D? DosPesos(string arteDosPesos) =>
		arteDosPesos.Length == 0 || PesoDeTreino.ArteSoNoCorpoDeTeste ? null
		: PesoDeTreino.Folha(arteDosPesos, CatalogoDeItens.Visual) is { } folha ? De(folha, PesoDeTreino.PoseDoIcone) : null;

	/// <summary>
	/// O nome da animacao que um `icon_state` do DM vira na folha convertida: o mesmo saneamento do
	/// conversor de `.dmi` (minusculas, tudo que nao e letra ou digito vira `_`), e o estado vazio vira
	/// "default". E A regra -- quem quiser comparar estados compara por aqui, nao pelo texto cru.
	/// </summary>
	public static string NomeDaAnimacao(string estado) => estado.Length > 0 ? Sanear(estado) : "default";

	/// <summary>
	/// A folha TEM este estado com quadro? Distingue o fallback FIEL do defeito: no BYOND um
	/// `icon_state` que nao existe no `.dmi` mostra o estado padrao da folha (e "Camera Computer" com
	/// `PDA.dmi`/"Computer" sai igual ao PDA, la e aqui); ja duas folhas DIFERENTES dividindo um quadro
	/// e o carregador errado. A bancada da aba Tech usa isto pra so acusar o segundo caso.
	/// </summary>
	public static bool TemEstado(string arte, string estado)
	{
		if (arte.Length == 0 || !ResourceLoader.Exists(arte)) return false;
		if (FolhasPresas.Carregar(arte) is not { } f) return false;
		string anim = NomeDaAnimacao(estado);
		return f.HasAnimation(anim) && f.GetFrameCount(anim) > 0;
	}

	private static Texture2D? Carregar(string arte, string estado)
	{
		if (arte.Length == 0 || !ResourceLoader.Exists(arte)) return null;
		// (2026-12-22, o pedido 481) A peca que tem o corte da base nova mostra a arte nova tambem na mochila, no chao e nas grades.
		if (arte != EquipamentoNoCorpo.FolhaDoScouter && Geracoes480.TemPeca(arte) && Geracoes480.Retrato(arte) is { } novo) return novo;
		if (FolhasPresas.Carregar(arte) is not { } f) return null;

		// O NOME DO ESTADO PASSA PELO MESMO SANEAMENTO DO CONVERSOR -- "Radar" e "radar" sao a mesma
		// animacao, e um `.dmi` sem estado vira "default".
		string anim = NomeDaAnimacao(estado);
		if (!f.HasAnimation(anim) || f.GetFrameCount(anim) == 0)
		{
			// SEM O ESTADO PEDIDO, O PRIMEIRO QUE TEM QUADRO -- melhor um icone da folha certa do que
			// nenhum. E o que faz a folha de roupa servir de icone de item: o quadro de frente.
			anim = "";
			foreach (StringName a in f.GetAnimationNames())
				if (f.GetFrameCount(a) > 0) { anim = a; break; }
		}
		return anim.Length > 0 ? f.GetFrameTexture(anim, 0) : null;
	}

	/// <summary>O mesmo saneamento de nome que o conversor aplicou aos estados do `.dmi`.</summary>
	private static string Sanear(string s)
	{
		var sb = new System.Text.StringBuilder(s.Length);
		foreach (char c in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
		string r = sb.ToString().Trim('_');
		while (r.Contains("__")) r = r.Replace("__", "_");
		return r.Length == 0 ? "state" : r;
	}
}
