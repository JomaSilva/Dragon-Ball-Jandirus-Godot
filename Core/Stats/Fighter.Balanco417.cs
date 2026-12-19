// (2026-12-16, o pedido 417) Perfis medidos no 416. Aproxima os que demoravam mais sem elevar o piso de horas.
namespace Jandirus.Core.Stats;

public sealed partial class Fighter
{
	public static double RitmoTech417(double mod) => mod < 1 ? Math.Sqrt(Math.Max(mod, .1)) : mod;

	public static double CorrecaoDeTreino417(string raca, string classe, int etapa, bool sangue)
	{
		if (etapa is < 1 or > 3) return 1;
		var (segunda, terceira, quarta) = (raca, classe) switch
		{
			("Alien", _) => (1.12, 1.14, 1.15),
			("Arlian", _) => (1.11, 1.09, 1.09),
			(Races.BioAndroids.Raca, _) when !sangue => (1d, 1.06, 1.12),
			("Frost Demon", "Mutant Frost Demon") => (1.03, 1.06, 1.08),
			("Frost Demon", _) => (1.10, 1.11, 1.12),
			("Human", "Peak Human") => (1d, 1.07, 1.12),
			("Human", _) => (1.04, 1.10, 1.14),
			("Heran", "Epsilon") => (1d, 1.04, 1.07),
			("Majin", "Corrupted Majin") => (1d, 1.02, 1.06),
			("Majin", _) => (1.08, 1.10, 1.13),
			("Namekian", "Warrior clan") => (1d, 1.03, 1.06),
			("Namekian", "Dragon clan") => (1.04, 1.11, 1.14),
			("Namekian", _) => (1d, 1.07, 1.10),
			("Saibaman", _) => (1.07, 1.03, 1.03),
			("Shapeshifter", _) => (1.07, 1.01, 1.01),
			("Tsujin", _) => (1d, 1.04, 1.06),
			("Yardrat", _) => (1.03, 1.02, 1.02),
			_ => (1d, 1d, 1d)
		};
		return etapa == 1 ? segunda : etapa == 2 ? terceira : quarta;
	}
}
