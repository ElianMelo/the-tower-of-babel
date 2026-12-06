"""Run an authoring file in the open Blender through the Blender MCP add-on's socket (127.0.0.1:9876).

Same effect as blender_mcp_client.py's execute_blender_code, without needing the mcp package or uvx: the add-on
accepts {"type": "execute_code", "params": {"code": ...}} and answers with JSON.
    python blender_socket_client.py build_tools.py [--timeout 300]
"""
import argparse
import json
import socket
from pathlib import Path


def run(code, timeout=300, host='127.0.0.1', port=9876):
    with socket.create_connection((host, port), timeout=timeout) as s:
        s.sendall(json.dumps({'type': 'execute_code', 'params': {'code': code}}).encode('utf-8'))
        buf = b''
        while True:
            chunk = s.recv(65536)
            if not chunk:
                break
            buf += chunk
            try:
                return json.loads(buf.decode('utf-8'))
            except ValueError:
                continue
    return json.loads(buf.decode('utf-8'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('file', type=Path)
    parser.add_argument('--timeout', type=float, default=300)
    args = parser.parse_args()
    reply = run(args.file.read_text(encoding='utf-8-sig'), args.timeout)
    result = reply.get('result')
    if isinstance(result, dict) and 'result' in result:
        print(result['result'])
    else:
        print(json.dumps(reply, indent=1))
    if reply.get('status') != 'success':
        raise SystemExit(1)
