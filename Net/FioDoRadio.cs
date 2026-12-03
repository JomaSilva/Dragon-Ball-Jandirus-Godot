using Jandirus.Core.Social;
using LiteNetLib.Utils;

namespace Jandirus.Net;

/// <summary>
/// ============================ OS TRES PACOTES DO RADIO DO SCOUTER, ESCRITOS E LIDOS NUM LUGAR SO ============================
/// <see cref="Protocol.C2S.VozDeRadio"/>, <see cref="Protocol.S2C.VozDeRadio"/> e <see cref="Protocol.S2C.Radio"/>.
///
/// O ESCRITOR E O LEITOR DE CADA UM MORAM LADO A LADO de proposito. O leitor do LiteNetLib nao confere o fim do
/// pacote: um campo a mais num dos lados ESTOURA ou LE LIXO conforme o buffer do pool (medido em 2026-10-08, com
/// o `PeerLook`). Aqui as duas pontas chamam o par deste arquivo, e a bancada `--radioteste` faz a ida e volta
/// em memoria cobrando que nao sobre nem falte byte.
///
/// O CORPO, SEM O OPCODE: quem escreve poe o byte do opcode antes (o relay do servidor reusa um escritor e o
/// escreve na mao, como a voz de proximidade faz); quem le ja consumiu o opcode no despacho.
/// ==========================================================================================================================
/// </summary>
public static class FioDoRadio
{
	// =====================================================================
	// C2S.VozDeRadio -- `ushort seq` + `byte n` + n bytes de Opus
	// =====================================================================
	/// <summary>Um quadro saindo da boca de quem transmite. O mesmo corpo do `C2S.Voz`: nao ha "pra quem" nem "em que frequencia".</summary>
	public static void EscreverQuadroDeQuemFala(NetDataWriter w, ushort seq, byte[] dados, int tam,
												byte[]? anterior = null, int tamAnterior = 0)
	{
		w.Put(seq);
		w.Put((byte)tam);
		w.Put(dados, 0, tam);
		EscreverACopia(w, anterior, tamAnterior);
	}

	/// <summary>
	/// O inverso. Falso = pacote mentiroso (tamanho zero, maior que o teto, ou maior do que o que chegou) --
	/// descartado ANTES de ler o audio: o `GetBytes` estouraria, e a excecao viraria uma linha de log por quadro.
	/// </summary>
	public static bool LerQuadroDeQuemFala(NetDataReader r, byte[] destino, out ushort seq, out int tam) =>
		LerQuadroDeQuemFala(r, destino, out seq, out tam, out _);

	/// <summary>Como o de cima, e diz quantos bytes de cauda (<see cref="LerACopia"/>) ficaram no `destino`, logo depois do quadro.</summary>
	public static bool LerQuadroDeQuemFala(NetDataReader r, byte[] destino, out ushort seq, out int tam, out int cauda)
	{
		cauda = 0;
		seq = 0;
		tam = 0;
		if (r.AvailableBytes < 3) return false;
		seq = r.GetUShort();
		int n = r.GetByte();
		if (n == 0 || n > VozLocal.MaxBytesDeQuadro || n > destino.Length || r.AvailableBytes < n) return false;
		r.GetBytes(destino, n);
		tam = n;
		cauda = LerACopia(r, destino, n);
		return true;
	}

	// =====================================================================
	// A COPIA DO QUADRO ANTERIOR (pedido 235e) -- a CAUDA de todo pacote de voz, de perto e de radio, nos dois
	// sentidos: `byte m` + m bytes de Opus. Opcional: pacote sem cauda e o pacote de sempre.
	// =====================================================================
	/// <summary>Poe a copia do quadro anterior no fim do pacote. Sem copia (ou copia grande demais), nao escreve nada.</summary>
	public static void EscreverACopia(NetDataWriter w, byte[]? anterior, int tamAnterior)
	{
		if (anterior == null || tamAnterior <= 0 || tamAnterior > VozLocal.MaxBytesDeQuadro) return;
		w.Put((byte)tamAnterior);
		w.Put(anterior, 0, tamAnterior);
	}

	/// <summary>
	/// Le a cauda pro `destino`, a partir de `em` (logo depois do quadro), NO FORMATO DO FIO -- o byte do tamanho e o
	/// audio --, pra o servidor repassar o buffer como veio. Devolve quantos bytes a cauda ocupa (1 + m), ou zero.
	/// TAMANHO MENTIROSO E CAUDA IGNORADA, sem derrubar o quadro: a copia e um extra, e o quadro que veio com ela vale.
	/// </summary>
	public static int LerACopia(NetDataReader r, byte[] destino, int em)
	{
		if (r.AvailableBytes < 2) return 0;
		int m = r.GetByte();
		if (m == 0 || m > VozLocal.MaxBytesDeQuadro || em + 1 + m > destino.Length || r.AvailableBytes < m) return 0;
		destino[em] = (byte)m;
		r.GetBytes(destino, em + 1, m);
		return 1 + m;
	}

	/// <summary>O audio da copia, dentro de um buffer que tem o quadro (`tam` bytes) e a cauda logo depois. Vazio sem cauda.</summary>
	public static ReadOnlySpan<byte> ACopia(byte[] buffer, int tam, int cauda) =>
		cauda > 1 ? buffer.AsSpan(tam + 1, cauda - 1) : default;

	// =====================================================================
	// S2C.VozDeRadio -- `int falante` + `ushort seq` + `byte n` + n bytes de Opus
	// =====================================================================
	/// <summary>
	/// Um quadro repassado a quem tem direito de ouvir. SEM distancia e SEM parede (os dois bytes que o
	/// `S2C.Voz` carrega por ouvinte): radio nao tem perto nem longe, entao o pacote e IGUAL pra todo
	/// ouvinte e o servidor o monta uma vez so.
	/// </summary>
	/// <param name="cauda">(pedido 235e) Os bytes da copia do quadro anterior que estao no `dados` logo depois do quadro (ver <see cref="LerACopia"/>).</param>
	public static void EscreverQuadroPraQuemOuve(NetDataWriter w, int falante, ushort seq, byte[] dados, int tam, int cauda = 0)
	{
		w.Put(falante);
		w.Put(seq);
		w.Put((byte)tam);
		w.Put(dados, 0, tam + cauda);
	}

	/// <summary>O inverso. Falso = pacote mentiroso, pelo mesmo criterio de <see cref="LerQuadroDeQuemFala"/>.</summary>
	public static bool LerQuadroPraQuemOuve(NetDataReader r, byte[] destino, out int falante, out ushort seq, out int tam) =>
		LerQuadroPraQuemOuve(r, destino, out falante, out seq, out tam, out _);

	/// <summary>Como o de cima, e diz quantos bytes de cauda (<see cref="LerACopia"/>) ficaram no `destino`, logo depois do quadro.</summary>
	public static bool LerQuadroPraQuemOuve(NetDataReader r, byte[] destino, out int falante, out ushort seq, out int tam, out int cauda)
	{
		cauda = 0;
		falante = 0;
		seq = 0;
		tam = 0;
		if (r.AvailableBytes < 7) return false;
		falante = r.GetInt();
		seq = r.GetUShort();
		int n = r.GetByte();
		if (n == 0 || n > VozLocal.MaxBytesDeQuadro || n > destino.Length || r.AvailableBytes < n) return false;
		r.GetBytes(destino, n);
		tam = n;
		cauda = LerACopia(r, destino, n);
		return true;
	}

	// =====================================================================
	// S2C.Radio -- `ushort frequencia`
	// =====================================================================
	/// <summary>O estado do MEU radio: a frequencia que o servidor guarda na ficha.</summary>
	public static void EscreverEstado(NetDataWriter w, int frequencia) => w.Put((ushort)RadioDoScouter.Sanear(frequencia));

	public static int LerEstado(NetDataReader r) => RadioDoScouter.Sanear(r.GetUShort());
}
