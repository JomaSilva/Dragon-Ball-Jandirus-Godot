namespace Jandirus.Core.Races;

/// <summary>
/// (2026-12-16, o pedido 403) DemonEvolve.dm. A mudanca permanente do corpo preserva a Ascensao.
/// Os indices 111 a 113 viajam em Appearance.Corpo, fora das opcoes de criacao.
/// </summary>
public static class EvolucaoDemonio
{
	public const string AvisoDeLiberacao = "Um poder monstruoso desperta dentro de você. A habilidade Evoluir está disponível.";
	public const double BpMinimo = 1_000_000;
	public const double Ganho = 1_000_000;
	public const int CorpoInicial = 3;
	public const int PrimeiroCorpo = 111;
	private const string Pasta = "res://Assets/Sprites/Character Icons/Demons/";
	public const string FolhaInicial = Pasta + "DemonForm1.tres";

	// (2026-12-18, o pedido 430) O novo corpo e unico. Os dois indices antigos tambem resolvem para ele nas copias e na tela de slots.
	public static readonly Appearance.Rgb CorPrimaria = new(0xa4, 0x86, 0xc8);
	public static readonly Appearance.Rgb CorSecundaria = new(0xda, 0x2c, 0x2c);
	public static readonly string[] Corpos = ["res://Assets/Sprites/Demon430/Janemba.tres"];

	public static bool EhCorpoEvoluido(int corpo) => corpo is >= PrimeiroCorpo and <= 113;
	public static string? FolhaDoCorpo(int corpo) => EhCorpoEvoluido(corpo) ? Corpos[0] : null;
}
