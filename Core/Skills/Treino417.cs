namespace Jandirus.Core.Skills;

// (2026-12-16, o pedido 417) O mesmo catalogo alimenta a compra, a arvore do cliente e a recusa do ensino.
public static class Treino417
{
	public const string Despertar = "/datum/skill/Magic_Awakening";
	public const string Raiz = "/datum/skill/tree/Magic";

	internal static void Aplicar(SkillCatalog cat)
	{
		if (cat.Get(Raiz) is not { } magia || cat.Get(Despertar) != null) return;
		cat.Acrescentar(new Skill {
			Path = Despertar, Nome = "Despertar interior", Tipo = "Magic", Tier = 3, MaxNivel = 1, Comum = true, Ligada = true,
			Desc = "Libere seu potencial no painel de treino. A magia define o teto de 1,5x a 3,5x. Treine 6 h para retirar sem penalidade.",
			PreReqs = ["/datum/skill/Magic_Workout"]
		});
		magia.Galhos = [.. magia.Galhos, Despertar];
	}

	public static bool Exclusiva(SkillCatalog cat, string caminho)
	{
		bool exclusiva = false;
		foreach (var pai in cat.Arvores)
		{
			if (!pai.Galhos.Contains(caminho)) continue;
			if (!cat.ArvorePorRaca.Values.Any(lista => lista.Contains(pai.Path))
				&& !cat.ArvorePorClasse.Values.Any(lista => lista.Contains(pai.Path))) return false;
			exclusiva = true;
		}
		return exclusiva;
	}
}
