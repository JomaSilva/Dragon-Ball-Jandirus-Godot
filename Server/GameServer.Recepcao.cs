using Godot;
using LiteNetLib;
using Cronometro = System.Diagnostics.Stopwatch;

namespace Jandirus.Server;

// (2026-12-19, o pedido 451) Em vez de datar o passo quando o quadro finalmente o le, carimbar na entrega da LiteNetLib.
// Uma unica fila preserva a ordem entre entrada, comandos e saida. Nenhum callback da rede toca em Godot ou no mundo.
public partial class GameServer
{
	private enum EventoRede : byte { Pedido, Conexao, Pacote, Saida }
	private readonly record struct Entrega(EventoRede Tipo, NetPeer? Par = null, NetPacketReader? Leitor = null,
		ConnectionRequest? Pedido = null, long Recebido = 0);

	private readonly object _trancaDeEntregas = new();
	private Queue<Entrega> _entradas = new(), _leitura = new();

	private void Wire()
	{
		_listener.ConnectionRequestEvent += pedido => Enfileirar(new(EventoRede.Pedido, Pedido: pedido));
		_listener.PeerConnectedEvent += peer => Enfileirar(new(EventoRede.Conexao, peer));
		_listener.PeerDisconnectedEvent += (peer, info) =>
		{
			// A biblioteca ja devolve eventos sem dados ao pool. Os dados adicionais de saida nao sao usados.
			if (info.AdditionalData is { IsNull: false } extra) extra.Recycle();
			Enfileirar(new(EventoRede.Saida, peer));
		};
		_listener.NetworkReceiveEvent += (peer, reader, _, _) => Enfileirar(new(EventoRede.Pacote, peer, reader));
	}

	private void Enfileirar(Entrega e)
	{
		lock (_trancaDeEntregas) _entradas.Enqueue(e with { Recebido = Cronometro.GetTimestamp() });
	}

	// (2026-12-19, o pedido 451) Um evento de saida pode falhar ao gravar. Se o quadro foi interrompido,
	// terminar o lote antigo primeiro. So a troca dos buffers segura a rede, nunca a leitura.
	private void PrepararLeitura()
	{
		if (_leitura.Count != 0) return;
		lock (_trancaDeEntregas) (_entradas, _leitura) = (_leitura, _entradas);
	}

	private void LerEntregas()
	{
		PrepararLeitura();
		while (_leitura.TryDequeue(out Entrega e))
		{
			switch (e.Tipo)
			{
				case EventoRede.Pedido: AoPedirConexao(e.Pedido!); break;
				case EventoRede.Conexao: GD.Print($"[server] conexao de {e.Par!.Address}"); break;
				case EventoRede.Saida:
					long comeco = Cronometro.GetTimestamp();
					Drop(e.Par!);
					PerfEvento(comeco, PerfSaida);
					break;
				case EventoRede.Pacote: AtenderPacote(e.Par!, e.Leitor!, e.Recebido); break;
			}
		}
	}

	private void AtenderPacote(NetPeer peer, NetPacketReader reader, long recebido)
	{
		long comeco = Cronometro.GetTimestamp();
		int tipo = reader.AvailableBytes > 0 ? reader.PeekByte() : 0;
		try { Handle(peer, reader, recebido); }
		catch (Exception ex) { GD.PushWarning($"[server] pacote invalido de {peer.Address}: {ex.Message}"); }
		finally { reader.Recycle(); }
		PerfEvento(comeco, tipo);
	}

	private void PararRecepcao()
	{
		_net.Stop();
		lock (_trancaDeEntregas)
		{
			while (_entradas.TryDequeue(out Entrega entrada)) entrada.Leitor?.Recycle();
			while (_leitura.TryDequeue(out Entrega pendente)) pendente.Leitor?.Recycle();
		}
	}
}
