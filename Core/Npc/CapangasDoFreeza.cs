namespace Jandirus.Core.Npc;

/// <summary>
/// (2026-11-05, o pedido 230) AS FOLHAS DO CUI E DAS FORCAS ESPECIAIS GINYU que sao folha propria -- as de alien da pasta que o dono apontou:
/// o Cui (`Race Kui`), o Ginyu (`Race Ginyu`), o Burter (`Alien, Burter`) e o Guldo (`Alien, Guldo`). O Jeice e o Recoome sao corpo de humano
/// (o dono) e vem pela lista da raca, como todo corpo.
///
/// Pelo caminho da 18 e da tropa (<see cref="Androides"/>, <see cref="FolhasDaTropa"/>): fora do catalogo (ninguem as escolhe na criacao), num
/// indice reservado do `Appearance.Corpo` -- 217 a 220, logo depois da tropa --, escrito pelo servidor DEPOIS do saneamento
/// (`GameServer.AparenciaDeNpc`) e devolvido como folha pelo `VisualCatalog.CorpoSprite` nos dois lados do fio. O molde crava o NOME do
/// personagem no `"corpo"` (o `"Cui"`, o `"Ginyu"`...), e nao o da folha. A armadura dos soldados do Freeza (*"todos eles usam a armadura dos
/// soldados de freeza"*) e a que o molde crava em `"roupa"`.
/// </summary>
public static class CapangasDoFreeza
{
	/// <summary>217: logo depois da tropa (211 a 216).</summary>
	public const int PrimeiroCorpo = 217;

	/// <summary>Os nomes que o molde crava no `"corpo"`, na ordem das folhas.</summary>
	public static readonly string[] Nomes = ["Cui", "Ginyu", "Burter", "Guldo"];

	/// <summary>As folhas, na ordem dos nomes.</summary>
	public static readonly string[] Folhas =
	[
		"res://Assets/Sprites/Character Icons/Aliens/Race Kui.tres",
		"res://Assets/Sprites/Character Icons/Aliens/Race Ginyu.tres",
		"res://Assets/Sprites/Character Icons/Aliens/Alien, Burter.tres",
		"res://Assets/Sprites/Character Icons/Aliens/Alien, Guldo.tres",
	];

	/// <summary>A folha deste indice de corpo, ou nula quando ele nao e de um dos quatro.</summary>
	public static string? FolhaDoCorpo(int corpo) =>
		corpo >= PrimeiroCorpo && corpo < PrimeiroCorpo + Folhas.Length ? Folhas[corpo - PrimeiroCorpo] : null;

	/// <summary>O indice reservado do personagem que o molde crava no `"corpo"`, ou nulo quando o nome nao e de um dos quatro.</summary>
	public static int? IndiceReservado(string nomeNoMolde)
	{
		int i = Array.FindIndex(Nomes, n => string.Equals(n, nomeNoMolde, StringComparison.Ordinal));
		return i < 0 ? null : PrimeiroCorpo + i;
	}
}
