using LiteNetLib.Utils;

namespace Jandirus.Net;

// (2026-12-14, o pedido 377) A ordem na tela e do servidor. O numero identifica a origem nas duas pontas.
public enum OrigemDaQuest : byte
{
	ServicoDoAlem = 1,
	SnakeWay = 2,
	DeverDoCargo = 3,
	TarefaDoDeus = 4,
	MissaoDaPatrulha = 5,
	VilaoDoInferno = 6,
	TorneioDoOutroMundo = 7,
}

public readonly record struct TarefaDaQuest(string Texto, bool Feita);
public readonly record struct QuestAtiva(byte Origem, string Titulo, string Rodape, List<TarefaDaQuest> Tarefas);
public readonly record struct QuestsState(List<QuestAtiva> Quests);

public static class FioDasQuests
{
	public const int MaxQuests = 6, MaxTarefas = 4, MaxTitulo = 64, MaxRodape = 120, MaxTexto = 200;

	// GetString(teto) devolve vazio acima do teto. Cortamos na escrita, antes do par se a fronteira o dividir.
	private static string Cortar(string s, int teto)
	{
		if (s.Length <= teto) return s;
		return char.IsHighSurrogate(s[teto - 1]) ? s[..(teto - 1)] : s[..teto];
	}

	// (2026-12-14, o pedido 377) O nome pode conter a pontuacao das frases. O comprimento separa cada campo,
	// e os tetos sao os mesmos do pacote. Assim o cliente e o servidor concordam sobre o que mudou.
	public static string Assinatura(QuestsState estado)
	{
		if (estado.Quests.Count == 0) return "";
		var sig = new System.Text.StringBuilder();
		void Campo(string texto) => sig.Append(texto.Length).Append(':').Append(texto);
		foreach (QuestAtiva q in estado.Quests.Take(MaxQuests))
		{
			sig.Append((char)q.Origem);
			Campo(Cortar(q.Titulo, MaxTitulo));
			Campo(Cortar(q.Rodape, MaxRodape));
			sig.Append((char)Math.Min(q.Tarefas.Count, MaxTarefas));
			foreach (TarefaDaQuest tarefa in q.Tarefas.Take(MaxTarefas))
			{
				Campo(Cortar(tarefa.Texto, MaxTexto));
				sig.Append(tarefa.Feita ? '1' : '0');
			}
		}
		return sig.ToString();
	}

	public static void Escrever(NetDataWriter w, QuestsState estado)
	{
		int n = Math.Min(estado.Quests.Count, MaxQuests);
		w.Put((byte)n);
		for (int i = 0; i < n; i++)
		{
			QuestAtiva q = estado.Quests[i];
			w.Put(q.Origem);
			w.Put(Cortar(q.Titulo, MaxTitulo));
			w.Put(Cortar(q.Rodape, MaxRodape));
			int m = Math.Min(q.Tarefas.Count, MaxTarefas);
			w.Put((byte)m);
			for (int k = 0; k < m; k++)
			{
				TarefaDaQuest tarefa = q.Tarefas[k];
				w.Put(Cortar(tarefa.Texto, MaxTexto));
				w.Put(tarefa.Feita);
			}
		}
	}

	public static QuestsState Ler(NetDataReader r)
	{
		int n = r.GetByte();
		if (n > MaxQuests) throw new System.IO.InvalidDataException();
		var lista = new List<QuestAtiva>(n);
		for (int i = 0; i < n; i++)
		{
			byte origem = r.GetByte();
			string titulo = r.GetString(MaxTitulo), rodape = r.GetString(MaxRodape);
			int m = r.GetByte();
			if (m > MaxTarefas) throw new System.IO.InvalidDataException();
			var tarefas = new List<TarefaDaQuest>(m);
			for (int k = 0; k < m; k++) tarefas.Add(new(r.GetString(MaxTexto), r.GetBool()));
			lista.Add(new(origem, titulo, rodape, tarefas));
		}
		return new(lista);
	}
}
