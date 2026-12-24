using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Client;

/// <summary>
/// (2026-10-31, o pedido 198i) A MISSAO DA PATRULHA GALACTICA como o cliente a sabe (`S2C.MissaoDaPatrulha`): se este personagem e da
/// Patrulha, a missao de agora e o endereco do planeta dela na carta. Quem desenha e o botao "missão da Patrulha" da carta estelar
/// (`MenuJogo.Patrulha.cs`). Ver `GameServer.CargoDaPatrulha.cs`.
/// </summary>
public partial class GameClient
{
	// (2026-12-19, o pedido 452) O proprio mapa usa a mesma grade do servidor. Nao chega uma lista de mundos nem a ficha de outros pilotos.
	public BuscaGalactica? BuscaAtual { get; private set; }
	public event Action? BuscaMudou;

	internal static BuscaGalactica? LerBusca452(NetDataReader leitor, ulong seed)
	{
		int nivel = leitor.GetByte();
		if (nivel == 0 || nivel > Jandirus.Core.Npc.PatrulhaGalactica.NivelMaximo) return null;
		var centro = leitor.GetVec();
		return BuscaGalactica.CentroValido(centro) ? BuscaGalactica.Criar(seed, centro, nivel) : null;
	}

	internal void PorBusca452(BuscaGalactica? busca)
	{
		if (ReferenceEquals(BuscaAtual, busca)) return;
		BuscaAtual = busca;
		BuscaMudou?.Invoke();
	}

	/// <summary>O que o cliente sabe da missao: membro, a frase, e o endereco do planeta na carta (quando ele esta nela).</summary>
	public readonly record struct MissaoDaPatrulhaVista(bool Membro, bool TemMissao, string Texto, bool NaCarta, int Sx, int Sy, int Orbita, ulong Semente);

	public MissaoDaPatrulhaVista MissaoDaPatrulha { get; private set; }

	/// <summary>A missao mudou (o botao do Nav se refaz quando a aba e aberta).</summary>
	public event Action? MissaoDaPatrulhaMudou;

	private void LerMissaoDaPatrulha(NetDataReader reader)
	{
		bool membro = reader.GetBool();
		if (!membro) { PorAMissao(default); return; }
		if (!reader.GetBool()) { PorAMissao(new MissaoDaPatrulhaVista(true, false, "", false, 0, 0, 0, 0)); return; }
		string texto = reader.GetString();
		if (!reader.GetBool()) { PorAMissao(new MissaoDaPatrulhaVista(true, true, texto, false, 0, 0, 0, 0)); return; }
		int sx = reader.GetInt();
		int sy = reader.GetInt();
		int orbita = reader.GetByte();
		ulong semente = reader.GetULong();
		PorAMissao(new MissaoDaPatrulhaVista(true, true, texto, true, sx, sy, orbita, semente));
	}

	private void PorAMissao(MissaoDaPatrulhaVista m)
	{
		MissaoDaPatrulha = m;
		MissaoDaPatrulhaMudou?.Invoke();
	}

	// =====================================================================
	// A PATRULHA NA ABA CARGOS (2026-12-05, o pedido 290)
	// =====================================================================
	/// <summary>
	/// O RABO DA PATRULHA no `S2C.Cargos` (`GameServer.EscreverAPatrulhaNaAba`): se veio (servidor velho nao manda), se EU sou membro, o que me
	/// falta pra entrar ("" = entro), os nomes que vieram e o total de membros (o resto do total e o "e mais N" do cartao).
	/// </summary>
	public readonly record struct PatrulhaNaAbaVista(bool Veio, bool Membro, string Falta, string[] Nomes, int Total)
	{
		/// <summary>O que o cartao desenha, num texto: o pedaco da Patrulha na assinatura da aba (`MenuJogo.Cargos.cs`).</summary>
		public string Assinatura => $"{Veio}|{Membro}|{Falta}|{Total}|{string.Join(",", Nomes ?? [])}";
	}

	/// <summary>A Patrulha como a ultima lista de cargos a trouxe -- quem desenha e o cartao da Patrulha Galactica na aba Cargos.</summary>
	public PatrulhaNaAbaVista PatrulhaNaAba { get; private set; }

	/// <summary>
	/// LE O RABO, com os tetos do escritor (`PatrulhaGalactica.FaltaNoFio`, `Protocol.MaxNomeNoFio`). Estatica de proposito: a bancada
	/// `--cargopgteste` (K10) desmonta o pacote do servidor por ESTE leitor, e nao por uma copia dele.
	/// </summary>
	public static PatrulhaNaAbaVista LerAPatrulhaDaAba(NetDataReader reader)
	{
		if (reader.AvailableBytes <= 0) return default;   // o servidor de antes do pedido 290 acaba nos tronos
		bool membro = reader.GetBool();
		string falta = reader.GetString(Jandirus.Core.Npc.PatrulhaGalactica.FaltaNoFio);
		var nomes = new string[reader.GetByte()];
		for (int i = 0; i < nomes.Length; i++) nomes[i] = reader.GetString(Jandirus.Net.Protocol.MaxNomeNoFio);
		int total = reader.GetUShort();
		return new PatrulhaNaAbaVista(true, membro, falta, nomes, total);
	}
}
