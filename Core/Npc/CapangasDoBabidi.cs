namespace Jandirus.Core.Npc;

/// <summary>
/// (2026-12-17, o pedido 421) Os corpos 221 a 223 continuam com Pui Pui, Dabura e Babidi. O Yakon usa 224.
/// As folhas dos chefes tem rosto e roupas proprios, sem alterar as opcoes de quem joga com a raca Demon.
/// </summary>
public static class CapangasDoBabidi
{
	/// <summary>221: logo depois dos capangas do Freeza (217 a 220).</summary>
	public const int PrimeiroCorpo = 221;

	/// <summary>Os nomes que o molde crava no `"corpo"`, na ordem das folhas.</summary>
	public static readonly string[] Nomes = ["Pui Pui", "Dabura", "Babidi", "Yakon"];

	/// <summary>As folhas, na ordem dos nomes.</summary>
	public static readonly string[] Folhas =
	[
		"res://Assets/Sprites/Character Icons/Aliens/Alien 6.tres",
		"res://Assets/Sprites/Capangas421/Dabura.tres",
		"res://Assets/Sprites/Character Icons/Misc/Babidi.tres",
		"res://Assets/Sprites/Capangas421/Yakon.tres",
	];

	/// <summary>Este indice de corpo e de um dos quatro?</summary>
	public static bool EhCorpoReservado(int corpo) => corpo >= PrimeiroCorpo && corpo < PrimeiroCorpo + Folhas.Length;

	/// <summary>A folha deste indice de corpo, ou nula quando ele nao e de um dos quatro.</summary>
	public static string? FolhaDoCorpo(int corpo) => EhCorpoReservado(corpo) ? Folhas[corpo - PrimeiroCorpo] : null;

	/// <summary>O indice reservado do personagem que o molde crava no `"corpo"`, ou nulo quando o nome nao e de um dos quatro.</summary>
	public static int? IndiceReservado(string nomeNoMolde)
	{
		int i = Array.FindIndex(Nomes, n => string.Equals(n, nomeNoMolde, StringComparison.Ordinal));
		return i < 0 ? null : PrimeiroCorpo + i;
	}
}
