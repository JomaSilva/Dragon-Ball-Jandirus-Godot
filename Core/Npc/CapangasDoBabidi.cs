namespace Jandirus.Core.Npc;

/// <summary>
/// (2026-11-13, o pedido 232) AS FOLHAS DO COMECO DA SAGA DO BOO -- o Pui Pui (`Aliens/Alien 6`), o Dabura (`Demons/Demon - Form 1`) e o
/// Babidi (`Misc/Babidi`), as que o dono apontou. Pelo caminho dos capangas do Freeza (<see cref="CapangasDoFreeza"/>): um indice reservado do
/// `Appearance.Corpo` por personagem -- 221 a 223, logo depois deles --, escrito pelo servidor DEPOIS do saneamento (`GameServer.AparenciaDeNpc`)
/// e devolvido como folha pelo `VisualCatalog.CorpoSprite` nos dois lados do fio. O molde crava o NOME do personagem no `"corpo"` (o
/// `"Pui Pui"`, o `"Dabura"`, o `"Babidi"`), e nao o da folha.
///
/// E SEM OS OLHOS DE GENTE POR CIMA (`VisualCatalog.CorpoTemRosto`): as tres folhas ja trazem o rosto desenhado, e a camada de olhos cairia em
/// cima dos olhos amarelos do Pui Pui e acima dos verdes do Dabura. A folha do Dabura tambem e um corpo da raca Demon no catalogo (qualquer
/// jogador a escolhe na criacao): o indice reservado e o que separa O Dabura -- sem olhos e sem roupa por cima -- de um Demon com a mesma folha.
/// </summary>
public static class CapangasDoBabidi
{
	/// <summary>221: logo depois dos capangas do Freeza (217 a 220).</summary>
	public const int PrimeiroCorpo = 221;

	/// <summary>Os nomes que o molde crava no `"corpo"`, na ordem das folhas.</summary>
	public static readonly string[] Nomes = ["Pui Pui", "Dabura", "Babidi"];

	/// <summary>As folhas, na ordem dos nomes.</summary>
	public static readonly string[] Folhas =
	[
		"res://Assets/Sprites/Character Icons/Aliens/Alien 6.tres",
		"res://Assets/Sprites/Character Icons/Demons/Demon - Form 1.tres",
		"res://Assets/Sprites/Character Icons/Misc/Babidi.tres",
	];

	/// <summary>Este indice de corpo e de um dos tres?</summary>
	public static bool EhCorpoReservado(int corpo) => corpo >= PrimeiroCorpo && corpo < PrimeiroCorpo + Folhas.Length;

	/// <summary>A folha deste indice de corpo, ou nula quando ele nao e de um dos tres.</summary>
	public static string? FolhaDoCorpo(int corpo) => EhCorpoReservado(corpo) ? Folhas[corpo - PrimeiroCorpo] : null;

	/// <summary>O indice reservado do personagem que o molde crava no `"corpo"`, ou nulo quando o nome nao e de um dos tres.</summary>
	public static int? IndiceReservado(string nomeNoMolde)
	{
		int i = Array.FindIndex(Nomes, n => string.Equals(n, nomeNoMolde, StringComparison.Ordinal));
		return i < 0 ? null : PrimeiroCorpo + i;
	}
}
