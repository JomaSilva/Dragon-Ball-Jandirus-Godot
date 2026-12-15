using Jandirus.Core.Ranks;

namespace Jandirus.Core.World;

/// <summary>
/// (2026-12-14, o pedido 377) O mesmo texto serve ao servidor e a prova da traducao. O Core nao depende do fio. A ordem
/// dos selos segue os numeros de OrigemDaQuest, que o servidor le ao montar os cartoes e o cliente ao desenha-los.
/// </summary>
public static class QuestsNaTela
{
	public static string SeloDe(byte origem) => origem switch
	{
		1 => "SERVIÇO DO OUTRO MUNDO",
		2 => "OUTRO MUNDO",
		3 => "DEVER DO CARGO",
		4 => "DEUS DA DESTRUIÇÃO",
		5 => "PATRULHA GALÁCTICA",
		6 => "VILÃO DO INFERNO",
		7 => "TORNEIO DO OUTRO MUNDO",
		_ => "",
	};

	public static string TextoDoLugar(LugarDoServico lugar) => lugar switch
	{
		LugarDoServico.PalacioDaPrincesa => "estar no palácio da Princesa Serpente",
		LugarDoServico.PlanetaDoKaioh => "estar no planeta do Sr. Kaioh",
		_ => "",
	};

	/// <summary>(2026-12-14, o pedido 377) A marca do lugar diz onde o jogador esta agora. Sair de la nao apaga os segundos ganhos.</summary>
	public static (string Texto, bool Feita)[] TarefasDoServico(FichaDoAlem f, LugarDoServico ondeEsta)
	{
		if (ServicosDoAlem.Get(f.Atual) is not { } s) return [];
		string andamento = ServicosDoAlem.Andamento(f);
		if (s.Tipo is TipoDeServico.Meditar or TipoDeServico.Treinar)
			return [(TextoDoLugar(s.Lugar), ondeEsta == s.Lugar), (andamento, false)];
		return [(andamento, s.Tipo == TipoDeServico.Nocaute && f.Progresso >= s.Meta)];
	}

	public static string RodapeDePrazo(long minutos) => $"prazo: {minutos} min";

	public const string TituloDaSnakeWay = "Snake Way";
	public const string TarefaDaSnakeWay = "correr a pé até a cabeça da serpente";
	public const string RodapeDaSnakeWay = "voar antes do fim cancela a corrida";

	public static (string Texto, bool Feita)[] TarefasDoInferno(string nome, bool noInferno) =>
		[("ir ao Inferno", noInferno), ($"derrotar o alvo {nome}", false)];

	/// <summary>(2026-12-14, o pedido 377) O nome do adversario do torneio fica cru no ingles. O do vilao do Inferno traduz.</summary>
	public static (string Texto, bool Feita)[] TarefasDoTorneio(string oponente) =>
	[
		("inscrever-se no torneio", true),
		(oponente.Length == 0 ? "esperar a sua luta" : $"vencer a luta contra {oponente}", false),
		("vencer o torneio", false),
	];

	/// <summary>(2026-12-14, o pedido 377) So o servico e a verba tem progresso que se pode ler antes da volta do minuto.</summary>
	public static (string Texto, bool Feita) TarefaDoDever(FichaDeMissao f, bool doOutroMundo)
	{
		string nome = MissoesDeCargo.NomeCurto(f, doOutroMundo);
		return f.Tarefa switch
		{
			TipoDeTarefa.Servico => ($"{nome}: {Math.Min(f.Progresso, f.Meta)}/{f.Meta} pontos", f.Progresso >= f.Meta),
			TipoDeTarefa.Verba => (nome, f.Progresso >= 1),
			_ => (nome, false),
		};
	}

	public static string RodapeDeDever(string prazo, int falhas, int teto) => $"prazo: {prazo} | falhas: {falhas}/{teto}";

	public static string TarefaDoDeus(string alvo, string planeta) =>
		planeta.Length > 0 ? $"destruir o planeta {planeta}" : $"eliminar {alvo}";

	public const string TituloForagido = "Foragido";
	public const string TituloProcurado = "Procurado";
	public const string TituloVilao = "Vilão";

	public static (string Texto, bool Feita)[] TarefasDaPatrulha(string planeta, bool noPlaneta, string alvo, bool entregar)
	{
		string ordem = alvo.Length == 0 ? "derrotar o foragido"
			: entregar ? $"derrotar {alvo} e entregá-lo à Patrulha" : $"derrotar o alvo {alvo}";
		return [($"seguir para {planeta}", noPlaneta), (ordem, false)];
	}
}
