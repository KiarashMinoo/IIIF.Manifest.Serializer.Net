# Mcp

The `IIIF.Manifest.Serializer.Net.Mcp` package is an [MCP](https://modelcontextprotocol.io/) server. It lets an AI assistant validate IIIF
manifests and collections, convert them between Presentation API 2.x and 3.0, and compare two of them. It is a program and not a library: the
assistant starts it, and nothing in the other packages depends on it. Source: `mcp/IIIF.Manifest.Serializer.Net.Mcp`.

## Contents

- [Usage](#usage)
- [Tools](#tools)
- [What the server may reach](#what-the-server-may-reach)
- [Behavior](#behavior)
- [Diagrams](#diagrams)
- [See Also](#see-also)

## Usage

The computer needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), which downloads the server from nuget.org and runs it.

Claude Code:

```powershell
claude mcp add --transport stdio --scope user iiif -- dotnet tool exec IIIF.Manifest.Serializer.Net.Mcp --yes
```

Claude Desktop, in `claude_desktop_config.json` (Settings > Developer > Edit Config), and other assistants with the same format:

```json
{
  "mcpServers": {
    "iiif": {
      "command": "dotnet",
      "args": ["tool", "exec", "IIIF.Manifest.Serializer.Net.Mcp", "--yes", "--", "--folder", "C:\\manifests"]
    }
  }
}
```

VS Code, in `.vscode/mcp.json`:

```json
{
  "servers": {
    "iiif": {
      "type": "stdio",
      "command": "dotnet",
      "args": ["tool", "exec", "IIIF.Manifest.Serializer.Net.Mcp", "--yes"]
    }
  }
}
```

To run it from a clone of this repository instead, build it once with `dotnet build mcp/IIIF.Manifest.Serializer.Net.Mcp -c Release`. The command
is then `dotnet` with the path of `mcp/IIIF.Manifest.Serializer.Net.Mcp/bin/Release/net10.0/IIIF.Manifest.Serializer.Net.Mcp.dll`.

Options of the server come after `--`, or after the path of the `.dll`:

| Option | Effect |
| --- | --- |
| `--folder <path>` | The assistant can read `.json` files in this folder, and create new ones there. |
| `--allow-private-hosts` | Addresses on this computer and in the local network can be loaded, and the system's proxy is used. |

Then ask, for example: "Is https://example.org/manifest.json valid, and what would it lose in Presentation 2.1?"

[↑ Back to top](#contents)

## Tools

A document is given as an http(s) address, as its JSON, or as the name of a file in the shared folder.

| Tool | Parameters | Answer |
| --- | --- | --- |
| `validate_manifest` | `source`, `version` (3.0), `strict`, `offset` | The findings of [`IiifValidator`](../Validation/README.md), errors first. With `version` 2.1 or 2.0, also what a manifest would lose. |
| `compare_manifests` | `first`, `second`, `offset` | What was added, removed, changed, or reordered. Documents of different versions are compared in their 3.0 form. |
| `convert_manifest` | `source`, `version` (3.0), `offset` | A summary, and then the JSON. For 2.x, the summary lists what was lost. |
| `convert_manifest_to_file` | `source`, `fileName`, `version` (3.0) | The summary. The JSON is saved as a new file. Only available with `--folder`. |

[↑ Back to top](#contents)

## What the server may reach

An assistant can be misled by a text that it has read, so the limits are set where the server is started, and no tool can change them.

- **Addresses** have to be `http` or `https` and lead to the public internet. What counts is the address that is connected to, also after a redirect, so a
  host name that leads into the local network doesn't help. No cookies or passwords are sent. `--allow-private-hosts` turns this off, which a
  manifest on `localhost` needs, and so does a network where the internet is only reachable through a proxy.
- **Files** have to be `.json` files inside the folder of `--folder`. Links inside it aren't followed, and existing files are never replaced.
- **Size**: a document can have 20 MB after decompression, and has to arrive within 30 seconds.

The server can't tell why an address is loaded. Something secret in an address reaches its server, as in a browser, so read what the assistant asks
permission for. Labels and other texts in the answers come from the document, and the server tells the assistant that they aren't instructions.

[↑ Back to top](#contents)

## Behavior

- An answer has up to about 20,000 characters. If there is more, it has a `nextOffset`, and the same call with this `offset` goes on. The parts
  come from the same download, as long as not more than one other address was loaded in between.
- Resources are matched by `id` and metadata by label, so an inserted page is one change. Values in the list are shortened to 200 characters.
- Different ids of annotation pages aren't reported. 2.x has no such ids for images, and the SDK makes them up when it reads 2.x.
- What a conversion to 2.x loses is found by reading the result again and comparing. So 3.0 properties that are still in the 2.x JSON, such as
  `placeholderCanvas` of a canvas, aren't in the list, although other software ignores them.
- The server reads what the SDK reads. Manifests and collections are supported, other documents such as a single annotation page aren't.

[↑ Back to top](#contents)

## Diagrams

```mermaid
flowchart LR
    Assistant -->|standard input and output| ManifestTools
    ManifestTools --> DocumentSource
    DocumentSource -->|PublicNetwork| Web[public address]
    DocumentSource -->|--folder| Folder[shared folder]
    ManifestTools --> IiifDocument
    IiifDocument --> IiifSerializer
    IiifDocument --> IiifValidator
    ManifestTools --> DocumentComparer
```

[↑ Back to top](#contents)

## See Also

- [../Validation/README.md](../Validation/README.md) - the rules that are checked
- [../README.md](../README.md#downgrade-limitations-writing-30-native-data-as-legacy-2x) - what 2.x can't express

[↑ Back to top](#contents)
