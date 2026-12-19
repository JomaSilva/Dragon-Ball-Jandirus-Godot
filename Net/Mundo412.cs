using Jandirus.Core.World;
using LiteNetLib.Utils;

namespace Jandirus.Net;

// (2026-12-16, o pedido 412) O cliente recebe apenas indices efemeros. Nao recebe a assinatura de uma conta nem o verbo de uma oferta.
public sealed class Quadro412
{
	public string Aba = "";
	public int Nonce;
	public ulong Zona;
	public List<(string Rotulo, string Dica, bool Botao)> Linhas = [];
	public List<(Vec2 Lugar, string Nome)> Locais = [];

	// (2026-12-17, o pedido 426) O servidor associa precos aos indices da oferta. Texto e traducao nao determinam o custo.
	public readonly Dictionary<int, (double Valor, bool Recursos)> Precos426 = [];
	public string Aviso426 = "";
	public double Zeni426 = double.NaN, Recursos426 = double.NaN;

	public void Escrever(NetDataWriter w)
	{
		w.Put(Aba);
		w.Put(Nonce);
		w.Put(Zona);
		w.Put((byte)Linhas.Count);
		foreach (var l in Linhas) { w.Put(l.Rotulo); w.Put(l.Dica); w.Put(l.Botao); }
		w.Put((byte)Locais.Count);
		foreach (var l in Locais) { w.Put(l.Lugar.X); w.Put(l.Lugar.Y); w.Put(l.Nome); }
		// Extensao no fim do quadro: o inicio e os indices das linhas continuam no mesmo lugar.
		w.Put(Zeni426);
		w.Put(Recursos426);
		w.Put(Aviso426);
		w.Put((byte)Precos426.Count);
		foreach (var (i, custo) in Precos426) { w.Put((byte)i); w.Put(custo.Valor); w.Put(custo.Recursos); }
	}

	public static Quadro412 Ler(NetDataReader r)
	{
		var q = new Quadro412 { Aba = r.GetString(32), Nonce = r.GetInt(), Zona = r.GetULong() };
		int n = r.GetByte();
		for (int i = 0; i < n; i++) q.Linhas.Add((r.GetString(1024), r.GetString(384), r.GetBool()));
		n = r.GetByte();
		for (int i = 0; i < n; i++) q.Locais.Add((new Vec2(r.GetFloat(), r.GetFloat()), r.GetString(192)));
		if (r.AvailableBytes < 19) return q;
		q.Zeni426 = r.GetDouble();
		q.Recursos426 = r.GetDouble();
		q.Aviso426 = r.GetString(384);
		if (r.AvailableBytes == 0) return q;
		n = r.GetByte();
		for (int i = 0; i < n && r.AvailableBytes >= 10; i++)
		{
			int linha = r.GetByte();
			double preco = r.GetDouble();
			bool recursos = r.GetBool();
			if (linha < q.Linhas.Count && q.Linhas[linha].Botao && double.IsFinite(preco) && preco > 0)
				q.Precos426[linha] = (preco, recursos);
		}
		return q;
	}
}

// (2026-12-16, o pedido 417) Uma copia por proprietario, separada dos pontos publicos de cada mapa.
public readonly record struct Capital417(int Id, bool Pane, bool Aqui, Vec2 Local, bool TemCeu, Vec2 Ceu);

public sealed class Vestes412
{
	public ulong Zona;
	public List<(int Id, int Partes, string Titulo, string Gesto)> Pessoas = [];
	public List<(Vec2 Lugar, string Nome, int Tipo)> Pontos = [];
	public List<Capital417> Capitais417 = [];

	public void Escrever(NetDataWriter w)
	{
		w.Put(Zona);
		w.Put((ushort)Pessoas.Count);
		foreach (var p in Pessoas) { w.Put(p.Id); w.Put(p.Partes); w.Put(p.Titulo); w.Put(p.Gesto); }
		w.Put((ushort)Pontos.Count);
		foreach (var m in Pontos) { w.Put(m.Lugar.X); w.Put(m.Lugar.Y); w.Put(m.Nome); w.Put(m.Tipo); }
		w.Put((ushort)Capitais417.Count);
		foreach (var c in Capitais417)
		{
			w.Put(c.Id); w.Put(c.Pane); w.Put(c.Aqui); w.Put(c.Local.X); w.Put(c.Local.Y);
			w.Put(c.TemCeu); w.Put(c.Ceu.X); w.Put(c.Ceu.Y);
		}
	}

	public static Vestes412 Ler(NetDataReader r)
	{
		var x = new Vestes412 { Zona = r.GetULong() };
		int n = r.GetUShort();
		for (int i = 0; i < n; i++) x.Pessoas.Add((r.GetInt(), r.GetInt(), r.GetString(100), r.GetString(80)));
		n = r.GetUShort();
		for (int i = 0; i < n; i++) x.Pontos.Add((new Vec2(r.GetFloat(), r.GetFloat()), r.GetString(160), r.GetInt()));
		n = r.GetUShort();
		for (int i = 0; i < n; i++)
			x.Capitais417.Add(new(r.GetInt(), r.GetBool(), r.GetBool(), new(r.GetFloat(), r.GetFloat()), r.GetBool(), new(r.GetFloat(), r.GetFloat())));
		return x;
	}
}
